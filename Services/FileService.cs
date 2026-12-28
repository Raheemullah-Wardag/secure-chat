using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using SecureChat.Api.Data;
using SecureChat.Api.DSA;
using SecureChat.Api.DTOs;
using SecureChat.Api.Hubs;
using SecureChat.Api.Models;
using SecureChat.Api.Services.Email;
using SecureChat.Api.Services.Storage;

namespace SecureChat.Api.Services;

public class FileService : IFileService
{
    private readonly AppDbContext _db;
    private readonly IConversationService _conversations;
    private readonly IMessageBufferService _buffer;
    private readonly IStorageClient _storage;
    private readonly IRateLimiter _rateLimiter;
    private readonly IPresenceTracker _presence;
    private readonly IEmailService _email;
    private readonly IHubContext<ChatHub> _hubContext;
    private readonly IConfiguration _config;

    
    private static readonly RateLimitPolicy DownloadRatePolicy = new(
        Capacity: 5,
        RefillTokensPerSecond: 2.0
    );

    public FileService(
        AppDbContext db,
        IConversationService conversations,
        IMessageBufferService buffer,
        IStorageClient storage,
        IRateLimiter rateLimiter,
        IPresenceTracker presence,
        IEmailService email,
        IHubContext<ChatHub> hubContext,
        IConfiguration config)
    {
        _db = db;
        _conversations = conversations;
        _buffer = buffer;
        _storage = storage;
        _rateLimiter = rateLimiter;
        _presence = presence;
        _email = email;
        _hubContext = hubContext;
        _config = config;
    }

    public async Task<FileUploadResult> UploadFallbackFileAsync(
        int uploaderId,
        Guid conversationId,
        IFormFile file,
        int? ttlMinutes = null,
        CancellationToken ct = default)
    {
        if (file is null || file.Length <= 0)
        {
            return new FileUploadResult(FileActionStatus.InvalidInput, ErrorMessage: "File cannot be empty.");
        }

        if (!await _conversations.IsParticipantAsync(conversationId, uploaderId))
        {
            return new FileUploadResult(FileActionStatus.Forbidden, ErrorMessage: "You are not a participant in this conversation.");
        }

        int defaultTtl = int.TryParse(_config["Storage:DefaultTtlMinutes"], out int t) ? t : 1440;
        int effectiveTtl = ttlMinutes.HasValue ? Math.Clamp(ttlMinutes.Value, 1, 10080) : defaultTtl;

        Guid fileId = Guid.NewGuid();
        string safeName = Path.GetFileName(file.FileName);
        string contentType = string.IsNullOrWhiteSpace(file.ContentType) ? "application/octet-stream" : file.ContentType;
        string objectKey = $"{conversationId}/{fileId}_{safeName}";
        DateTime now = DateTime.UtcNow;
        DateTime expiresAt = now.AddMinutes(effectiveTtl);

        // Stream directly to S3 (does not buffer whole file in RAM)
        await using (var stream = file.OpenReadStream())
        {
            await _storage.UploadAsync(objectKey, stream, contentType, ct);
        }

        var storedFile = new StoredFile
        {
            Id = fileId,
            ConversationId = conversationId,
            UploaderId = uploaderId,
            FileName = safeName,
            ContentType = contentType,
            FileSizeBytes = file.Length,
            ObjectKey = objectKey,
            UploadedAtUtc = now,
            ExpiresAtUtc = expiresAt,
            IsExpired = false
        };

        var message = new Message
        {
            ConversationId = conversationId,
            SenderId = uploaderId,
            Content = $"[Fallback File] {safeName} ({file.Length} bytes)",
            Type = MessageType.File,
            FileName = safeName,
            FileSizeBytes = file.Length,
            ContentType = contentType,
            StoredFileId = fileId,
            FileExpiresAtUtc = expiresAt,
            SentAtUtc = now
        };

        _db.StoredFiles.Add(storedFile);
        _db.Messages.Add(message);
        await _db.SaveChangesAsync(ct);

        string uploaderName = await _db.Users
            .Where(u => u.Id == uploaderId)
            .Select(u => u.Username)
            .FirstAsync(ct);

        var dto = new MessageDto(
            message.Id,
            message.ConversationId,
            message.SenderId,
            uploaderName,
            message.Content,
            message.Type,
            message.SentAtUtc,
            message.FileName,
            message.FileSizeBytes,
            message.ContentType,
            message.TransferId,
            message.StoredFileId,
            message.FileExpiresAtUtc
        );

        // Broadcast to any online participants via SignalR
        var participantIds = await _conversations.GetParticipantIdsAsync(conversationId);
        await _conversations.PromoteConversationForParticipantsAsync(conversationId, participantIds);
        _buffer.AppendNewMessageToOpenWindows(conversationId, dto, participantIds);
        await _hubContext.Clients.Users(participantIds.Select(id => id.ToString()).ToList())
            .SendAsync("ReceiveMessage", dto, ct);

        // Notify offline recipients via MailKit
        var offlineIds = participantIds.Where(id => id != uploaderId && !_presence.IsOnline(id)).ToList();
        if (offlineIds.Count > 0)
        {
            var offlineUsers = await _db.Users
                .Where(u => offlineIds.Contains(u.Id))
                .Select(u => new { u.Email, u.Username })
                .ToListAsync(ct);

            foreach (var u in offlineUsers)
            {
                await _email.SendOfflineNotificationAsync(
                    u.Email, u.Username, uploaderName,
                    $"{safeName} ({file.Length} bytes) — expires at {expiresAt:u}",
                    isFile: true);
            }
        }

        return new FileUploadResult(FileActionStatus.Success, dto);
    }

    public async Task<FileDownloadResult> DownloadFileAsync(int requesterId, Guid fileId, CancellationToken ct = default)
    {
        // 1. DSA Token Bucket Rate Limiter (prevents download bandwidth abuse)
        var limit = _rateLimiter.AllowRequest("file:download", requesterId.ToString(), DownloadRatePolicy);
        if (!limit.Allowed)
        {
            return new FileDownloadResult(
                FileActionStatus.RateLimited,
                ErrorMessage: $"Download rate limit exceeded. Try again in {limit.RetryAfterSeconds}s.",
                RetryAfterSeconds: limit.RetryAfterSeconds
            );
        }

        var storedFile = await _db.StoredFiles.FirstOrDefaultAsync(f => f.Id == fileId, ct);
        if (storedFile is null)
        {
            return new FileDownloadResult(FileActionStatus.NotFound, ErrorMessage: "File not found.");
        }

        // 2. Participant authorization check
        if (!await _conversations.IsParticipantAsync(storedFile.ConversationId, requesterId))
        {
            return new FileDownloadResult(FileActionStatus.Forbidden, ErrorMessage: "Access denied.");
        }

        // 3. TTL expiry check
        if (storedFile.IsExpired || storedFile.ExpiresAtUtc <= DateTime.UtcNow)
        {
            return new FileDownloadResult(FileActionStatus.Expired, ErrorMessage: "This fallback file has expired and was purged.");
        }

        var (stream, contentType) = await _storage.DownloadAsync(storedFile.ObjectKey, ct);
        return new FileDownloadResult(FileActionStatus.Success, stream, contentType, storedFile.FileName);
    }
}