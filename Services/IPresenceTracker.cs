namespace SecureChat.Api.Services;

public interface IPresenceTracker
{
    bool UserConnected(int userId, string connectionId);
    bool UserDisconnected(int userId, string connectionId);
    bool IsOnline(int userId);
    IReadOnlyCollection<int> GetOnlineUserIds();
}