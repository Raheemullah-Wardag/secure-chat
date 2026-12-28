using Microsoft.EntityFrameworkCore;
using SecureChat.Api.Data;
using SecureChat.Api.DSA;
using SecureChat.Api.DTOs;
using SecureChat.Api.Models;

namespace SecureChat.Api.Services;

public class MessageService : IMessageService
{
    private readonly AppDbContext _db;
    private readonly IConversationService _conversations;
    private readonly IRateLimiter _rateLimiter;
    private readonly IMessageBufferService _buffer;

    // Anti-spam chat bucket: 15 burst messages, refills 2 messages/second
    private static readonly RateLimitPolicy ChatRatePolicy = new(
        Capacity: 15,
        RefillTokensPerSecond: 2.0
    );

    public MessageService(
        AppDbContext db,
        IConversationService conversations,
        IRateLimiter rateLimiter,
        IMessageBufferService buffer)
    {
        _db = db;
        _conversations = conversations;
        _rateLimiter = rateLimiter;
        _buffer = buffer;
    }

    public async Task<MessageSendResult> SendMessageAsync(int senderId, Guid conversationId, string content)
    {
        // 1. DSA Token Bucket anti-flood check
        var limit = _rateLimiter.AllowRequest("chat:send", senderId.ToString(), ChatRatePolicy);
        if (!limit.Allowed)
        {
            return new MessageSendResult(
                MessageSendStatus.RateLimited,
                ErrorMessage: $"Message rate limit exceeded. Try again in {limit.RetryAfterSeconds}s.",
                RetryAfterSeconds: limit.RetryAfterSeconds
            );
        }

        // 2. Validate message text
        string cleaned = content?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(cleaned) || cleaned.Length > 2000)
        {
            return new MessageSendResult(
                MessageSendStatus.InvalidInput,
                ErrorMessage: "Message must be between 1 and 2000 characters."
            );
        }

        // 3. Authorization check: sender must belong to conversation
        bool isParticipant = await _conversations.IsParticipantAsync(conversationId, senderId);
        if (!isParticipant)
        {
            return new MessageSendResult(
                MessageSendStatus.Forbidden,
                ErrorMessage: "You are not a participant in this conversation."
            );
        }

        // 4. Persist message in SQLite
        var message = new Message
        {
            ConversationId = conversationId,
            SenderId = senderId,
            Content = cleaned,
            Type = MessageType.Text,
            SentAtUtc = DateTime.UtcNow
        };

        _db.Messages.Add(message);
        await _db.SaveChangesAsync();

        string senderUsername = await _db.Users
            .Where(u => u.Id == senderId)
            .Select(u => u.Username)
            .FirstAsync();

        var participantIds = await _conversations.GetParticipantIdsAsync(conversationId);

        var dto = new MessageDto(
            message.Id,
            message.ConversationId,
            message.SenderId,
            senderUsername,
            message.Content,
            message.Type,
            message.SentAtUtc
        );

        await _conversations.PromoteConversationForParticipantsAsync(conversationId, participantIds);
        _buffer.AppendNewMessageToOpenWindows(conversationId, dto, participantIds);

        return new MessageSendResult(MessageSendStatus.Success, dto, participantIds);
    }

    public async Task<MessageSendResult> RecordP2PFileMessageAsync(
        int senderId,
        Guid conversationId,
        Guid transferId,
        string fileName,
        long fileSizeBytes,
        string contentType)
    {
        var limit = _rateLimiter.AllowRequest("chat:file", senderId.ToString(), ChatRatePolicy);
        if (!limit.Allowed)
        {
            return new MessageSendResult(
                MessageSendStatus.RateLimited,
                ErrorMessage: $"File message rate limit exceeded. Try again in {limit.RetryAfterSeconds}s.",
                RetryAfterSeconds: limit.RetryAfterSeconds
            );
        }

        string cleanedFileName = fileName?.Trim() ?? string.Empty;
        string cleanedContentType = contentType?.Trim() ?? string.Empty;
        if (transferId == Guid.Empty || fileSizeBytes <= 0 || fileSizeBytes > 100_000_000 ||
            cleanedFileName.Length is 0 or > 255 ||
            cleanedFileName.Any(char.IsControl) ||
            cleanedContentType.Length is 0 or > 120)
        {
            return new MessageSendResult(
                MessageSendStatus.InvalidInput,
                ErrorMessage: "File metadata is invalid."
            );
        }

        bool isParticipant = await _conversations.IsParticipantAsync(conversationId, senderId);
        if (!isParticipant)
        {
            return new MessageSendResult(
                MessageSendStatus.Forbidden,
                ErrorMessage: "You are not a participant in this conversation."
            );
        }

        var message = new Message
        {
            ConversationId = conversationId,
            SenderId = senderId,
            Content = cleanedFileName,
            Type = MessageType.File,
            FileName = cleanedFileName,
            FileSizeBytes = fileSizeBytes,
            ContentType = cleanedContentType,
            TransferId = transferId,
            SentAtUtc = DateTime.UtcNow
        };

        _db.Messages.Add(message);
        await _db.SaveChangesAsync();

        string senderUsername = await _db.Users
            .Where(user => user.Id == senderId)
            .Select(user => user.Username)
            .FirstAsync();
        List<int> participantIds = await _conversations.GetParticipantIdsAsync(conversationId);

        var dto = new MessageDto(
            message.Id,
            message.ConversationId,
            message.SenderId,
            senderUsername,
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

        await _conversations.PromoteConversationForParticipantsAsync(conversationId, participantIds);
        _buffer.AppendNewMessageToOpenWindows(conversationId, dto, participantIds);

        return new MessageSendResult(MessageSendStatus.Success, dto, participantIds);
    }

    public async Task<PagedMessagesDto?> GetMessagesAsync(int requesterId, Guid conversationId, int page = 1, int pageSize = 20)
    {
        bool isParticipant = await _conversations.IsParticipantAsync(conversationId, requesterId);
        if (!isParticipant) return null;

        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = _db.Messages.Where(m => m.ConversationId == conversationId);
        int totalCount = await query.CountAsync();

        // Fetch newest page first, then order chronologically for chat display
        var items = await query
            .OrderByDescending(m => m.SentAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
          .Select(m => new MessageDto(
                m.Id,
                m.ConversationId,
                m.SenderId,
                m.Sender.Username,
                m.Content,
                m.Type,
                m.SentAtUtc,
                m.FileName,
                m.FileSizeBytes,
                m.ContentType,
                m.TransferId,
                m.StoredFileId,
                m.FileExpiresAtUtc
            ))
            .ToListAsync();

        items.Reverse();

        bool hasMore = (page * pageSize) < totalCount;
        return new PagedMessagesDto(conversationId, page, pageSize, totalCount, hasMore, items);
    }

    public async Task<MessageWindowDto?> GetOrLoadWindowAsync(int requesterId, Guid conversationId, int? pageSize = null)
    {
        if (!await _conversations.IsParticipantAsync(conversationId, requesterId))
            return null;

        var existing = _buffer.GetWindow(requesterId, conversationId);
        if (existing is not null)
            return existing;

        int take = Math.Clamp(pageSize ?? _buffer.DefaultPageSize, 1, 100);
        var query = _db.Messages.Where(m => m.ConversationId == conversationId);
        int totalCount = await query.CountAsync();

        var latestBatch = await query
            .OrderByDescending(m => m.SentAtUtc)
            .ThenByDescending(m => m.Id)
            .Take(take)
            .Select(m => new MessageDto(
                m.Id,
                m.ConversationId,
                m.SenderId,
                m.Sender.Username,
                m.Content,
                m.Type,
                m.SentAtUtc,
                m.FileName,
                m.FileSizeBytes,
                m.ContentType,
                m.TransferId,
                m.StoredFileId,
                m.FileExpiresAtUtc))
            .ToListAsync();

        latestBatch.Reverse();
        bool hasMoreOlder = totalCount > latestBatch.Count;
        _buffer.SetWindow(requesterId, conversationId, latestBatch, hasMoreOlder);
        return _buffer.GetWindow(requesterId, conversationId);
    }

    public async Task<MessageWindowDto?> LoadOlderIntoWindowAsync(
        int requesterId,
        Guid conversationId,
        int? pageSize = null)
    {
        if (!await _conversations.IsParticipantAsync(conversationId, requesterId))
            return null;

        if (!_buffer.HasWindow(requesterId, conversationId))
            return await GetOrLoadWindowAsync(requesterId, conversationId, pageSize);

        if (!_buffer.TryPeekFront(requesterId, conversationId, out var oldestVisible) || oldestVisible is null)
            return _buffer.GetWindow(requesterId, conversationId);

        int take = Math.Clamp(pageSize ?? _buffer.DefaultPageSize, 1, 100);
        var olderPlusOne = await _db.Messages
            .Where(m => m.ConversationId == conversationId &&
                        (m.SentAtUtc < oldestVisible.SentAtUtc ||
                         (m.SentAtUtc == oldestVisible.SentAtUtc &&
                          m.Id.CompareTo(oldestVisible.Id) < 0)))
            .OrderByDescending(m => m.SentAtUtc)
            .ThenByDescending(m => m.Id)
            .Take(take + 1)
            .Select(m => new MessageDto(
                m.Id,
                m.ConversationId,
                m.SenderId,
                m.Sender.Username,
                m.Content,
                m.Type,
                m.SentAtUtc,
                m.FileName,
                m.FileSizeBytes,
                m.ContentType,
                m.TransferId,
                m.StoredFileId,
                m.FileExpiresAtUtc))
            .ToListAsync();

        bool hasMoreOlder = olderPlusOne.Count > take;
        var olderBatch = olderPlusOne.Take(take).ToList();
        olderBatch.Reverse();
        _buffer.PrependOlderBatch(requesterId, conversationId, olderBatch, hasMoreOlder);
        return _buffer.GetWindow(requesterId, conversationId);
    }

    public async Task<DequeStatsDto?> GetWindowStatsAsync(int requesterId, Guid conversationId)
    {
        if (!await _conversations.IsParticipantAsync(conversationId, requesterId))
            return null;

        return _buffer.GetStats(requesterId, conversationId);
    }

    public void CloseWindow(int requesterId, Guid conversationId)
    {
        _buffer.CloseWindow(requesterId, conversationId);
    }
}