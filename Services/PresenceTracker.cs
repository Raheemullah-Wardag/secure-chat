using System.Collections.Concurrent;

namespace SecureChat.Api.Services;

public class PresenceTracker : IPresenceTracker
{
    // Maps UserId -> Set of active SignalR ConnectionIds (supports multi-tab)
    private readonly ConcurrentDictionary<int, HashSet<string>> _onlineUsers = new();

    public bool UserConnected(int userId, string connectionId)
    {
        var connections = _onlineUsers.GetOrAdd(userId, _ => new HashSet<string>());
        lock (connections)
        {
            bool wentOnline = connections.Count == 0;
            connections.Add(connectionId);
            return wentOnline;
        }
    }

    public bool UserDisconnected(int userId, string connectionId)
    {
        if (!_onlineUsers.TryGetValue(userId, out var connections))
            return false;

        lock (connections)
        {
            connections.Remove(connectionId);
            if (connections.Count == 0)
            {
                _onlineUsers.TryRemove(userId, out _);
                return true; // User is now completely offline
            }
            return false;
        }
    }

    public bool IsOnline(int userId)
    {
        return _onlineUsers.TryGetValue(userId, out var connections) && connections.Count > 0;
    }

    public IReadOnlyCollection<int> GetOnlineUserIds()
    {
        return _onlineUsers.Keys.ToList();
    }
}