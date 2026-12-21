using SecureChat.Api.DTOs;

namespace SecureChat.Api.Services;

public interface IConversationService
{
    Task<ConversationDto?> GetOrCreateDirectConversationAsync(int currentUserId, int targetUserId);
    Task<List<ConversationDto>> GetUserConversationsAsync(int userId);
    Task PromoteConversationForParticipantsAsync(Guid conversationId);
    Task<bool> IsParticipantAsync(Guid conversationId, int userId);
    Task<List<int>> GetParticipantIdsAsync(Guid conversationId);
}