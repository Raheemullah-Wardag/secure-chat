using System.Collections.Concurrent;
using SecureChat.Api.DSA;
using SecureChat.Api.DTOs;

namespace SecureChat.Api.Services;

public class ConversationCacheService : IConversationCacheService
{
    // One independent LruCache<Guid, ConversationDto> per userId (int)
    // Overall space = O(N * K), where N = active users, K = capacity per user
    private readonly ConcurrentDictionary<int, LruCache<Guid, ConversationDto>> _userCaches = new();
    private readonly int _capacityPerUser;

    public ConversationCacheService(IConfiguration config)
    {
        // Configurable capacity (set to 3 or 5 in appsettings.json to easily demo eviction!)
        _capacityPerUser = int.TryParse(config["Cache:RecentConversationsCapacity"], out int cap)
            ? Math.Max(1, cap)
            : 3;
    }

    public int Capacity => _capacityPerUser;

    public bool HasEntries(int userId)
        => _userCaches.TryGetValue(userId, out var cache) && cache.Count > 0;

    private LruCache<Guid, ConversationDto> GetOrCreateUserCache(int userId)
        => _userCaches.GetOrAdd(userId, _ => new LruCache<Guid, ConversationDto>(_capacityPerUser));

    public bool TryGetUserConversations(int userId, out List<ConversationDto> conversations)
    {
        if (_userCaches.TryGetValue(userId, out var cache) && cache.Count > 0)
        {
            conversations = cache.GetAllMostRecentFirst();
            cache.RecordHit();
            return true; // Cache Hit! Zero DB queries
        }

        // Record miss if cache exists or create empty one
        GetOrCreateUserCache(userId).RecordMiss();
        conversations = new List<ConversationDto>();
        return false; // Cache Miss -> caller queries DB once
    }

    public void PopulateFromDb(int userId, List<ConversationDto> newestFirstFromDb)
    {
        var cache = GetOrCreateUserCache(userId);

        // Insert oldest -> newest so the newest ends up at Head (MRU)
        foreach (var conv in newestFirstFromDb.Take(_capacityPerUser).Reverse())
        {
            cache.Put(conv.Id, conv);
        }
    }

    public void Put(int userId, ConversationDto conversation)
    {
        GetOrCreateUserCache(userId).Put(conversation.Id, conversation);
    }

    public bool TouchIfCached(int userId, Guid conversationId)
    {
        if (!_userCaches.TryGetValue(userId, out var cache))
            return false;

        return cache.Touch(conversationId);
    }

    public CacheStatsDto GetStats(int userId)
    {
        var cache = GetOrCreateUserCache(userId);
        var items = cache.GetAllMostRecentFirst();
        return new CacheStatsDto(
            userId,
            _capacityPerUser,
            cache.Count,
            cache.Hits,
            cache.Misses,
            cache.Evictions,
            items.Select(c => c.Id).ToList()
        );
    }
}