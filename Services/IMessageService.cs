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
    List<Guid>? ParticipantIds = null,
    string? ErrorMessage = null,
    double? RetryAfterSeconds = null
);

public interface IMessageService
{
    Task<MessageSendResult> SendMessageAsync(Guid senderId, Guid conversationId, string content);
    Task<PagedMessagesDto?> GetMessagesAsync(Guid requesterId, Guid conversationId, int page = 1, int pageSize = 20);
}