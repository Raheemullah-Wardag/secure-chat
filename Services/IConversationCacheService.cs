using SecureChat.Api.DTOs;

namespace SecureChat.Api.Services;

public record CacheStatsDto(int UserId, int Capacity, int CachedCount, int Hits, int Misses, int Evictions, List<Guid> OrderMostRecentFirst);

public interface IConversationCacheService
{
    int Capacity { get; }
    bool HasEntries(int userId);
    bool TryGetUserConversations(int userId, out List<ConversationDto> conversations);
    void PopulateFromDb(int userId, List<ConversationDto> newestFirstFromDb);
    void Put(int userId, ConversationDto conversation);
    bool TouchIfCached(int userId, Guid conversationId);
    CacheStatsDto GetStats(int userId);
}