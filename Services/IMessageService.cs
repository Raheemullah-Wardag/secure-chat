using SecureChat.Api.DTOs;

namespace SecureChat.Api.Services;

public enum MessageSendStatus
{
    Success,
    Forbidden,
    InvalidInput,
    RateLimited
}

public record MessageSendResult(
    MessageSendStatus Status,
    MessageDto? Message = null,
    List<int>? ParticipantIds = null,
    string? ErrorMessage = null,
    double? RetryAfterSeconds = null
);

public interface IMessageService
{
    Task<MessageSendResult> SendMessageAsync(int senderId, Guid conversationId, string content);
    Task<MessageSendResult> RecordP2PFileMessageAsync(
        int senderId,
        Guid conversationId,
        Guid transferId,
        string fileName,
        long fileSizeBytes,
        string contentType);
    Task<PagedMessagesDto?> GetMessagesAsync(int requesterId, Guid conversationId, int page = 1, int pageSize = 20);
}