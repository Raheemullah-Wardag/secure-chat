using SecureChat.Api.DTOs;

namespace SecureChat.Api.Services;

public class MessageBufferService : IMessageBufferService
{
    private readonly object _gate = new();
    private readonly Dictionary<(int RequesterId, Guid ConversationId), WindowState> _windows = new();

    public int DefaultPageSize => 20;

    public MessageWindowDto? GetWindow(int requesterId, Guid conversationId)
    {
        lock (_gate)
        {
            return _windows.TryGetValue((requesterId, conversationId), out var window)
                ? window.ToDto(conversationId)
                : null;
        }
    }

    public bool HasWindow(int requesterId, Guid conversationId)
    {
        lock (_gate)
        {
            return _windows.ContainsKey((requesterId, conversationId));
        }
    }

    public void SetWindow(int requesterId, Guid conversationId, List<MessageDto> messages, bool hasMoreOlder)
    {
        lock (_gate)
        {
            _windows[(requesterId, conversationId)] = new WindowState(messages, hasMoreOlder);
        }
    }

    public bool TryPeekFront(int requesterId, Guid conversationId, out MessageDto? oldestMessage)
    {
        lock (_gate)
        {
            if (_windows.TryGetValue((requesterId, conversationId), out var window) &&
                window.Messages.First is not null)
            {
                oldestMessage = window.Messages.First.Value;
                return true;
            }

            oldestMessage = null;
            return false;
        }
    }

    public void PrependOlderBatch(
        int requesterId,
        Guid conversationId,
        List<MessageDto> olderMessages,
        bool hasMoreOlder)
    {
        lock (_gate)
        {
            if (!_windows.TryGetValue((requesterId, conversationId), out var window))
                return;

            for (int i = olderMessages.Count - 1; i >= 0; i--)
                window.Messages.AddFirst(olderMessages[i]);
            window.HasMoreOlder = hasMoreOlder;
        }
    }

    public DequeStatsDto? GetStats(int requesterId, Guid conversationId)
    {
        lock (_gate)
        {
            if (!_windows.TryGetValue((requesterId, conversationId), out var window))
                return null;

            return new DequeStatsDto(
                conversationId,
                window.Messages.Count,
                window.HasMoreOlder,
                window.Messages.First?.Value.Id,
                window.Messages.Last?.Value.Id);
        }
    }

    public void AppendNewMessageToOpenWindows(Guid conversationId, MessageDto message, List<int> participantIds)
    {
        lock (_gate)
        {
            foreach (int participantId in participantIds)
            {
                if (_windows.TryGetValue((participantId, conversationId), out var window))
                    window.Messages.AddLast(message);
            }
        }
    }

    public void CloseWindow(int requesterId, Guid conversationId)
    {
        lock (_gate)
        {
            _windows.Remove((requesterId, conversationId));
        }
    }

    private sealed class WindowState
    {
        public WindowState(IEnumerable<MessageDto> messages, bool hasMoreOlder)
        {
            Messages = new LinkedList<MessageDto>(messages);
            HasMoreOlder = hasMoreOlder;
        }

        public LinkedList<MessageDto> Messages { get; }
        public bool HasMoreOlder { get; set; }

        public MessageWindowDto ToDto(Guid conversationId)
        {
            return new MessageWindowDto(conversationId, Messages.ToList(), HasMoreOlder);
        }
    }
}
