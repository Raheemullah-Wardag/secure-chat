using SecureChat.Api.Models;

namespace SecureChat.Api.DTOs;

public record UserSummaryDto(int Id, string Username, string Email);

public record ConversationDto(
    Guid Id,
    bool IsGroup,
    DateTime CreatedAtUtc,
    List<UserSummaryDto> Participants
);

public record MessageDto(
    Guid Id,
    Guid ConversationId,
    int SenderId,
    string SenderUsername,
    string Content,
    MessageType Type,
    DateTime SentAtUtc,
    string? FileName = null,
    long? FileSizeBytes = null,
    string? ContentType = null,
    Guid? TransferId = null,
    Guid? StoredFileId = null,
    DateTime? FileExpiresAtUtc = null
);

public record PagedMessagesDto(
    Guid ConversationId,
    int Page,
    int PageSize,
    int TotalCount,
    bool HasMore,
    List<MessageDto> Items
);

public record MessageWindowDto(
    Guid ConversationId,
    List<MessageDto> Items,
    bool HasMoreOlder
);

public record DequeStatsDto(
    Guid ConversationId,
    int MessageCount,
    bool HasMoreOlder,
    Guid? OldestMessageId,
    Guid? NewestMessageId
);