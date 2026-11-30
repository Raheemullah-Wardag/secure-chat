using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SecureChat.Api.Services;

namespace SecureChat.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/[controller]")]
public class ConversationsController : ControllerBase
{
    private readonly IConversationService _conversations;
    private readonly IMessageService _messages;

    public ConversationsController(IConversationService conversations, IMessageService messages)
    {
        _conversations = conversations;
        _messages = messages;
    }

    [HttpPost("direct/{targetUserId:guid}")]
    public async Task<IActionResult> GetOrCreateDirect(Guid targetUserId)
    {
        Guid currentUserId = GetCurrentUserId();
        var conv = await _conversations.GetOrCreateDirectConversationAsync(currentUserId, targetUserId);
        if (conv is null)
        {
            return BadRequest(new { message = "Target user does not exist or matches current user." });
        }
        return Ok(conv);
    }

    [HttpGet]
    public async Task<IActionResult> GetMyConversations()
    {
        var list = await _conversations.GetUserConversationsAsync(GetCurrentUserId());
        return Ok(list);
    }

    [HttpGet("{conversationId:guid}/messages")]
    public async Task<IActionResult> GetMessages(Guid conversationId, [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
    {
        var result = await _messages.GetMessagesAsync(GetCurrentUserId(), conversationId, page, pageSize);
        if (result is null)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied to this conversation." });
        }
        return Ok(result);
    }

    private Guid GetCurrentUserId()
    {
        return Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    }
}