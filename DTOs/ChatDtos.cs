using SecureChat.Api.Models;

namespace SecureChat.Api.DTOs;

public record UserSummaryDto(Guid Id, string Username, string Email);

public record ConversationDto(
    Guid Id,
    bool IsGroup,
    DateTime CreatedAtUtc,
    List<UserSummaryDto> Participants
);

public record MessageDto(
    Guid Id,
    Guid ConversationId,
    Guid SenderId,
    string SenderUsername,
    string Content,
    MessageType Type,
    DateTime SentAtUtc
);

public record PagedMessagesDto(
    Guid ConversationId,
    int Page,
    int PageSize,
    int TotalCount,
    bool HasMore,
    List<MessageDto> Items
);