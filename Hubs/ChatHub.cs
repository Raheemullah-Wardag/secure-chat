using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using SecureChat.Api.DSA;
using SecureChat.Api.DTOs;
using SecureChat.Api.Services;

namespace SecureChat.Api.Hubs;

[Authorize]
public class ChatHub : Hub
{
    private readonly IMessageService _messageService;
    private readonly IConversationService _conversationService;
    private readonly IPresenceTracker _presence;
    private readonly IRateLimiter _rateLimiter;

    private static readonly RateLimitPolicy SignalingPolicy = new(
        Capacity: 60, // High enough for bursty ICE candidates during WebRTC handshake
        RefillTokensPerSecond: 10.0
    );

    public ChatHub(
        IMessageService messageService,
        IConversationService conversationService,
        IPresenceTracker presence,
        IRateLimiter rateLimiter)
    {
        _messageService = messageService;
        _conversationService = conversationService;
        _presence = presence;
        _rateLimiter = rateLimiter;
    }

    public override async Task OnConnectedAsync()
    {
        int userId = GetCurrentUserId();
        bool wentOnline = _presence.UserConnected(userId, Context.ConnectionId);

        if (wentOnline)
        {
            await Clients.All.SendAsync("UserPresenceChanged", new { userId, isOnline = true });
        }

        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        int userId = GetCurrentUserId();
        bool wentOffline = _presence.UserDisconnected(userId, Context.ConnectionId);

        if (wentOffline)
        {
            await Clients.All.SendAsync("UserPresenceChanged", new { userId, isOnline = false });
        }

        await base.OnDisconnectedAsync(exception);
    }

    // --- Module 2: Real-Time Text Messaging ---

    public async Task SendMessage(Guid conversationId, string content)
    {
        int senderId = GetCurrentUserId();
        var result = await _messageService.SendMessageAsync(senderId, conversationId, content);

        if (result.Status != MessageSendStatus.Success || result.Message is null || result.ParticipantIds is null)
        {
            throw new HubException(result.ErrorMessage ?? "Failed to send message.");
        }

        var targetUserIds = result.ParticipantIds.Select(id => id.ToString()).ToList();
        await Clients.Users(targetUserIds).SendAsync("ReceiveMessage", result.Message);
    }

    public async Task Typing(Guid conversationId)
    {
        int senderId = GetCurrentUserId();
        if (!await _conversationService.IsParticipantAsync(conversationId, senderId))
            throw new HubException("Forbidden.");

        string username = Context.User?.FindFirstValue(ClaimTypes.Name) ?? "Someone";
        var participants = await _conversationService.GetParticipantIdsAsync(conversationId);
        var others = participants.Where(id => id != senderId).Select(id => id.ToString()).ToList();

        if (others.Count > 0)
        {
            await Clients.Users(others).SendAsync("UserTyping", new { conversationId, userId = senderId, username });
        }
    }

    // --- Module 3: WebRTC P2P Signaling & Presence ---

    public async Task<FileTransferInitResult> InitiateFileTransfer(
        Guid conversationId,
        int targetUserId,
        string fileName,
        long fileSizeBytes,
        string contentType)
    {
        int senderId = GetCurrentUserId();
        await EnsureBothParticipantsAsync(conversationId, senderId, targetUserId);

        if (fileSizeBytes <= 0 || fileSizeBytes > 100_000_000 ||
            string.IsNullOrWhiteSpace(fileName) ||
            fileName.Trim().Length > 255 || string.IsNullOrWhiteSpace(contentType) ||
            contentType.Trim().Length > 120)
        {
            return new FileTransferInitResult(false, null, false, "File metadata is invalid.");
        }

        bool peerOnline = _presence.IsOnline(targetUserId);
        if (!peerOnline)
        {
            // Module 4 will hook into this exact signal to route to S3 Fallback Storage
            return new FileTransferInitResult(
                Accepted: false,
                TransferId: null,
                PeerOnline: false,
                Reason: "Recipient is offline. Use Storage Fallback (Module 4)."
            );
        }

        return new FileTransferInitResult(
            Accepted: true,
            TransferId: Guid.NewGuid(),
            PeerOnline: true
        );
    }

    public async Task SendWebRtcOffer(Guid conversationId, int targetUserId, Guid transferId, string sdpOffer)
    {
        int senderId = GetCurrentUserId();
        CheckSignalingRateLimit(senderId);
        await EnsureBothParticipantsAsync(conversationId, senderId, targetUserId);

        var payload = new WebRtcOfferPayload(conversationId, senderId, transferId, sdpOffer);
        await Clients.User(targetUserId.ToString()).SendAsync("ReceiveWebRtcOffer", payload);
    }

    public async Task SendWebRtcAnswer(Guid conversationId, int targetUserId, Guid transferId, string sdpAnswer)
    {
        int senderId = GetCurrentUserId();
        CheckSignalingRateLimit(senderId);
        await EnsureBothParticipantsAsync(conversationId, senderId, targetUserId);

        var payload = new WebRtcAnswerPayload(conversationId, senderId, transferId, sdpAnswer);
        await Clients.User(targetUserId.ToString()).SendAsync("ReceiveWebRtcAnswer", payload);
    }

    public async Task SendIceCandidate(Guid conversationId, int targetUserId, Guid transferId, string candidateJson)
    {
        int senderId = GetCurrentUserId();
        CheckSignalingRateLimit(senderId);
        await EnsureBothParticipantsAsync(conversationId, senderId, targetUserId);

        var payload = new WebRtcIceCandidatePayload(conversationId, senderId, transferId, candidateJson);
        await Clients.User(targetUserId.ToString()).SendAsync("ReceiveIceCandidate", payload);
    }

    public async Task CompleteP2PFileTransfer(
        Guid conversationId,
        Guid transferId,
        string fileName,
        long fileSizeBytes,
        string contentType)
    {
        int senderId = GetCurrentUserId();
        var result = await _messageService.RecordP2PFileMessageAsync(
            senderId, conversationId, transferId, fileName, fileSizeBytes, contentType);

        if (result.Status != MessageSendStatus.Success || result.Message is null || result.ParticipantIds is null)
            throw new HubException(result.ErrorMessage ?? "Failed to record file message.");

        var targetUserIds = result.ParticipantIds.Select(id => id.ToString()).ToList();
        await Clients.Users(targetUserIds).SendAsync("ReceiveMessage", result.Message);
    }

    private void CheckSignalingRateLimit(int senderId)
    {
        var limit = _rateLimiter.AllowRequest("webrtc:signal", senderId.ToString(), SignalingPolicy);
        if (!limit.Allowed)
            throw new HubException($"Signaling rate limit exceeded. Retry in {limit.RetryAfterSeconds}s.");
    }

    private async Task EnsureBothParticipantsAsync(Guid conversationId, int senderId, int targetUserId)
    {
        if (senderId == targetUserId)
            throw new HubException("Cannot signal yourself.");

        bool senderOk = await _conversationService.IsParticipantAsync(conversationId, senderId);
        bool targetOk = await _conversationService.IsParticipantAsync(conversationId, targetUserId);

        if (!senderOk || !targetOk)
            throw new HubException("Both users must be participants in this conversation.");
    }

    private int GetCurrentUserId()
    {
        string? raw = Context.UserIdentifier ?? Context.User?.FindFirstValue(ClaimTypes.NameIdentifier);
        return int.TryParse(raw, out var id)
            ? id
            : throw new HubException("Invalid user identity.");
    }
}