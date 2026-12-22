using SecureChat.Api.DTOs;

namespace SecureChat.Api.Services;

public interface IConversationService
{
    Task<ConversationDto?> GetOrCreateDirectConversationAsync(int currentUserId, int targetUserId);
    Task<List<ConversationDto>> GetUserConversationsAsync(int userId);
    Task<List<ConversationDto>> GetRecentConversationsAsync(int userId);
    Task PromoteConversationForParticipantsAsync(Guid conversationId, List<int> participantIds);
    Task<bool> IsParticipantAsync(Guid conversationId, int userId);
    Task<List<int>> GetParticipantIdsAsync(Guid conversationId);
}