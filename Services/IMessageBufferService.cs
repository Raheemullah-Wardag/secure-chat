using SecureChat.Api.DTOs;

namespace SecureChat.Api.Services;

public interface IMessageBufferService
{
    int DefaultPageSize { get; }
    bool HasWindow(int userId, Guid conversationId);
    void SetWindow(int userId, Guid conversationId, IReadOnlyList<MessageDto> oldestToNewest, bool hasMoreOlder);
    void PrependOlderBatch(int userId, Guid conversationId, IReadOnlyList<MessageDto> olderOldestToNewest, bool hasMoreOlder);
    void AppendNewMessageToOpenWindows(Guid conversationId, MessageDto message, IEnumerable<int> participantIds);
    bool TryPeekFront(int userId, Guid conversationId, out MessageDto? oldestMessage);
    MessageWindowDto? GetWindow(int userId, Guid conversationId);
    DequeStatsDto? GetStats(int userId, Guid conversationId);
    void CloseWindow(int userId, Guid conversationId);
}
