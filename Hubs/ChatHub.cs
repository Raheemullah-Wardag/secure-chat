using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using SecureChat.Api.Services;

namespace SecureChat.Api.Hubs;

[Authorize]
public class ChatHub : Hub
{
    private readonly IMessageService _messageService;
    private readonly IConversationService _conversationService;

    public ChatHub(IMessageService messageService, IConversationService conversationService)
    {
        _messageService = messageService;
        _conversationService = conversationService;
    }

    public async Task SendMessage(Guid conversationId, string content)
    {
        Guid senderId = GetCurrentUserId();
        var result = await _messageService.SendMessageAsync(senderId, conversationId, content);

        if (result.Status != MessageSendStatus.Success || result.Message is null || result.ParticipantIds is null)
        {
            throw new HubException(result.ErrorMessage ?? "Failed to send message.");
        }

        // Push real-time message to all active connections of participants (sender + receiver)
        var targetUserIds = result.ParticipantIds.Select(id => id.ToString()).ToList();
        await Clients.Users(targetUserIds).SendAsync("ReceiveMessage", result.Message);
    }

    public async Task Typing(Guid conversationId)
    {
        Guid senderId = GetCurrentUserId();
        if (!await _conversationService.IsParticipantAsync(conversationId, senderId))
        {
            throw new HubException("Forbidden.");
        }

        string username = Context.User?.FindFirstValue(ClaimTypes.Name) ?? "Someone";
        var participants = await _conversationService.GetParticipantIdsAsync(conversationId);
        var others = participants.Where(id => id != senderId).Select(id => id.ToString()).ToList();

        if (others.Count > 0)
        {
            await Clients.Users(others).SendAsync("UserTyping", new { conversationId, userId = senderId, username });
        }
    }

    private Guid GetCurrentUserId()
    {
        string? raw = Context.UserIdentifier ?? Context.User?.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(raw, out var id)
            ? id
            : throw new HubException("Invalid user identity.");
    }
}