using System.Collections.Concurrent;
using SecureChat.Api.DSA;
using SecureChat.Api.DTOs;

namespace SecureChat.Api.Services;

public class MessageBufferService : IMessageBufferService
{
    private sealed class WindowEntry
    {
        public MessageDeque<MessageDto> Deque { get; }
        public bool HasMoreOlder { get; set; }

        public WindowEntry(int maxCapacity)
        {
            Deque = new MessageDeque<MessageDto>(maxCapacity);
        }
    }

    // Independent Deque per (UserId, ConversationId) pair
    private readonly ConcurrentDictionary<(int UserId, Guid ConversationId), WindowEntry> _windows = new();
    private readonly int _maxWindowMessages;

    public int DefaultPageSize { get; }

    public MessageBufferService(IConfiguration config)
    {
        DefaultPageSize = int.TryParse(config["MessageBuffer:PageSize"], out int p) ? Math.Clamp(p, 5, 100) : 20;
        _maxWindowMessages = int.TryParse(config["MessageBuffer:MaxWindowMessages"], out int m) ? Math.Max(20, m) : 200;
    }

    public bool HasWindow(int userId, Guid conversationId)
        => _windows.ContainsKey((userId, conversationId));

    public void SetWindow(int userId, Guid conversationId, IReadOnlyList<MessageDto> oldestToNewest, bool hasMoreOlder)
    {
        var entry = _windows.GetOrAdd((userId, conversationId), _ => new WindowEntry(_maxWindowMessages));
        lock (entry)
        {
            entry.Deque.Clear();
            entry.Deque.AppendBatch(oldestToNewest);
            entry.HasMoreOlder = hasMoreOlder;
        }
    }

    public void PrependOlderBatch(int userId, Guid conversationId, IReadOnlyList<MessageDto> olderOldestToNewest, bool hasMoreOlder)
    {
        if (!_windows.TryGetValue((userId, conversationId), out var entry))
            return;

        lock (entry)
        {
            entry.Deque.PrependOlderBatch(olderOldestToNewest);
            entry.HasMoreOlder = hasMoreOlder;
        }
    }

    public void AppendNewMessageToOpenWindows(Guid conversationId, MessageDto message, IEnumerable<int> participantIds)
    {
        foreach (int uid in participantIds)
        {
            if (_windows.TryGetValue((uid, conversationId), out var entry))
            {
                lock (entry)
                {
                    // Avoid duplicate back-append if already at Back
                    if (entry.Deque.TryPeekBack(out var back) && back?.Id == message.Id)
                        continue;

                    entry.Deque.PushBack(message);
                }
            }
        }
    }

    public bool TryPeekFront(int userId, Guid conversationId, out MessageDto? oldestMessage)
    {
        if (_windows.TryGetValue((userId, conversationId), out var entry))
        {
            return entry.Deque.TryPeekFront(out oldestMessage);
        }

        oldestMessage = null;
        return false;
    }

    public MessageWindowDto? GetWindow(int userId, Guid conversationId)
    {
        if (!_windows.TryGetValue((userId, conversationId), out var entry))
            return null;

        lock (entry)
        {
            return new MessageWindowDto(
                conversationId,
                entry.Deque.Count,
                entry.Deque.MaxCapacity,
                entry.HasMoreOlder,
                entry.Deque.FrontPrepends,
                entry.Deque.BackAppends,
                entry.Deque.ToList()
            );
        }
    }

    public DequeStatsDto? GetStats(int userId, Guid conversationId)
    {
        if (!_windows.TryGetValue((userId, conversationId), out var entry))
            return null;

        lock (entry)
        {
            entry.Deque.TryPeekFront(out var front);
            entry.Deque.TryPeekBack(out var back);

            return new DequeStatsDto(
                userId,
                conversationId,
                entry.Deque.Count,
                entry.Deque.MaxCapacity,
                entry.HasMoreOlder,
                entry.Deque.FrontPrepends,
                entry.Deque.BackAppends,
                front?.Id,
                front?.SentAtUtc,
                back?.Id,
                back?.SentAtUtc
            );
        }
    }

    public void CloseWindow(int userId, Guid conversationId)
    {
        if (_windows.TryRemove((userId, conversationId), out var entry))
        {
            lock (entry) entry.Deque.Clear();
        }
    }
}
