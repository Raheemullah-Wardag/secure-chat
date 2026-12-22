using Microsoft.EntityFrameworkCore;
using SecureChat.Api.Data;
using SecureChat.Api.DTOs;
using SecureChat.Api.Models;

namespace SecureChat.Api.Services;

public class ConversationService : IConversationService
{
    private readonly AppDbContext _db;
    private readonly IConversationCacheService _cache;

    public ConversationService(AppDbContext db, IConversationCacheService cache)
    {
        _db = db;
        _cache = cache;
    }

    public async Task<ConversationDto?> GetOrCreateDirectConversationAsync(int currentUserId, int targetUserId)
    {
        if (currentUserId == targetUserId) return null;

        bool targetExists = await _db.Users.AnyAsync(u => u.Id == targetUserId);
        if (!targetExists) return null;

        // Check if a 1-on-1 conversation already exists between these two users
        Guid? existingId = await _db.Conversations
            .Where(c => !c.IsGroup &&
                        c.Participants.Count == 2 &&
                        c.Participants.Any(p => p.UserId == currentUserId) &&
                        c.Participants.Any(p => p.UserId == targetUserId))
            .Select(c => (Guid?)c.Id)
            .FirstOrDefaultAsync();

        Guid conversationId;

        if (existingId.HasValue)
        {
            conversationId = existingId.Value;
        }
        else
        {
            var conversation = new Conversation { IsGroup = false };
            conversation.Participants.Add(new ConversationParticipant { UserId = currentUserId });
            conversation.Participants.Add(new ConversationParticipant { UserId = targetUserId });

            _db.Conversations.Add(conversation);
            await _db.SaveChangesAsync();
            conversationId = conversation.Id;
        }

        var dto = await _db.Conversations
            .Where(c => c.Id == conversationId)
            .Select(c => new ConversationDto(
                c.Id,
                c.IsGroup,
                c.CreatedAtUtc,
                c.Participants.Select(p => new UserSummaryDto(p.User.Id, p.User.Username, p.User.Email)).ToList()
            ))
            .FirstAsync();
        _cache.Put(currentUserId, dto);
        return dto;
    }

    public async Task<List<ConversationDto>> GetUserConversationsAsync(int userId)
    {
        var conversations = await _db.Conversations
            .Where(c => c.Participants.Any(p => p.UserId == userId))
            .OrderByDescending(c => c.Messages.Max(m => (DateTime?)m.SentAtUtc) ?? c.CreatedAtUtc)
            .Select(c => new ConversationDto(
                c.Id,
                c.IsGroup,
                c.CreatedAtUtc,
                c.Participants.Select(p => new UserSummaryDto(p.User.Id, p.User.Username, p.User.Email)).ToList()
            ))
            .ToListAsync();

        if (!_cache.HasEntries(userId))
            _cache.PopulateFromDb(userId, conversations);
        return conversations;
    }

    public async Task<List<ConversationDto>> GetRecentConversationsAsync(int userId)
    {
        if (_cache.TryGetUserConversations(userId, out var cached))
            return cached;

        var all = await GetUserConversationsAsync(userId);
        return all.Take(_cache.Capacity).ToList();
    }

    public async Task PromoteConversationForParticipantsAsync(Guid conversationId, List<int> participantIds)
    {
        bool needsDto = participantIds.Any(uid => !_cache.TouchIfCached(uid, conversationId));
        if (!needsDto)
            return;

        var conversation = await _db.Conversations
            .Where(c => c.Id == conversationId)
            .Select(c => new ConversationDto(
                c.Id,
                c.IsGroup,
                c.CreatedAtUtc,
                c.Participants.Select(p => new UserSummaryDto(p.User.Id, p.User.Username, p.User.Email)).ToList()
            ))
            .FirstOrDefaultAsync();

        if (conversation is null)
            return;

        foreach (int participantId in participantIds)
        {
            if (!_cache.TouchIfCached(participantId, conversationId))
                _cache.Put(participantId, conversation);
        }
    }

    public Task<bool> IsParticipantAsync(Guid conversationId, int userId)
    {
        return _db.ConversationParticipants
            .AnyAsync(cp => cp.ConversationId == conversationId && cp.UserId == userId);
    }

    public Task<List<int>> GetParticipantIdsAsync(Guid conversationId)
    {
        return _db.ConversationParticipants
            .Where(cp => cp.ConversationId == conversationId)
            .Select(cp => cp.UserId)
            .ToListAsync();
    }
}