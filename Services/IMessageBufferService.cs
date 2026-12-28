using SecureChat.Api.DTOs;

namespace SecureChat.Api.Services;

public interface IMessageBufferService
{
    int DefaultPageSize { get; }

    MessageWindowDto? GetWindow(int requesterId, Guid conversationId);
    bool HasWindow(int requesterId, Guid conversationId);
    void SetWindow(int requesterId, Guid conversationId, List<MessageDto> messages, bool hasMoreOlder);
    bool TryPeekFront(int requesterId, Guid conversationId, out MessageDto? oldestMessage);
    void PrependOlderBatch(
        int requesterId,
        Guid conversationId,
        List<MessageDto> olderMessages,
        bool hasMoreOlder);
    DequeStatsDto? GetStats(int requesterId, Guid conversationId);
    void AppendNewMessageToOpenWindows(Guid conversationId, MessageDto message, List<int> participantIds);
    void CloseWindow(int requesterId, Guid conversationId);
}
