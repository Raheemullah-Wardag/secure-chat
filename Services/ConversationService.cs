using Microsoft.EntityFrameworkCore;
using SecureChat.Api.Data;
using SecureChat.Api.DTOs;
using SecureChat.Api.Models;

namespace SecureChat.Api.Services;

public class ConversationService : IConversationService
{
    private readonly AppDbContext _db;

    public ConversationService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<ConversationDto?> GetOrCreateDirectConversationAsync(Guid currentUserId, Guid targetUserId)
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

        return await _db.Conversations
            .Where(c => c.Id == conversationId)
            .Select(c => new ConversationDto(
                c.Id,
                c.IsGroup,
                c.CreatedAtUtc,
                c.Participants.Select(p => new UserSummaryDto(p.User.Id, p.User.Username, p.User.Email)).ToList()
            ))
            .FirstAsync();
    }

    public async Task<List<ConversationDto>> GetUserConversationsAsync(Guid userId)
    {
        return await _db.Conversations
            .Where(c => c.Participants.Any(p => p.UserId == userId))
            .OrderByDescending(c => c.CreatedAtUtc)
            .Select(c => new ConversationDto(
                c.Id,
                c.IsGroup,
                c.CreatedAtUtc,
                c.Participants.Select(p => new UserSummaryDto(p.User.Id, p.User.Username, p.User.Email)).ToList()
            ))
            .ToListAsync();
    }

    public Task<bool> IsParticipantAsync(Guid conversationId, Guid userId)
    {
        return _db.ConversationParticipants
            .AnyAsync(cp => cp.ConversationId == conversationId && cp.UserId == userId);
    }

    public Task<List<Guid>> GetParticipantIdsAsync(Guid conversationId)
    {
        return _db.ConversationParticipants
            .Where(cp => cp.ConversationId == conversationId)
            .Select(cp => cp.UserId)
            .ToListAsync();
    }
}