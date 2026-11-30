using SecureChat.Api.DTOs;

namespace SecureChat.Api.Services;

public interface IConversationService
{
    Task<ConversationDto?> GetOrCreateDirectConversationAsync(Guid currentUserId, Guid targetUserId);
    Task<List<ConversationDto>> GetUserConversationsAsync(Guid userId);
    Task<bool> IsParticipantAsync(Guid conversationId, Guid userId);
    Task<List<Guid>> GetParticipantIdsAsync(Guid conversationId);
}