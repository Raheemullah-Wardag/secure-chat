using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Metadata;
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
    private readonly IConversationCacheService _cache;

    public ConversationsController(
        IConversationService conversations,
        IMessageService messages,
        IConversationCacheService cache)
    {
        _conversations = conversations;
        _messages = messages;
        _cache = cache;
    }

    [HttpPost("direct/{targetUserId:int}")]
    [ProducesResponseType(typeof(SecureChat.Api.DTOs.ConversationDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetOrCreateDirect(int targetUserId)
    {
        int currentUserId = GetCurrentUserId();
        var conv = await _conversations.GetOrCreateDirectConversationAsync(currentUserId, targetUserId);
        if (conv is null)
        {
            return BadRequest(new { message = "Target user does not exist or matches current user." });
        }
        return Ok(conv);
    }

    [HttpGet]
    [ProducesResponseType(typeof(List<SecureChat.Api.DTOs.ConversationDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetMyConversations()
    {
        var list = await _conversations.GetUserConversationsAsync(GetCurrentUserId());
        return Ok(list);
    }

    [HttpGet("recent")]
    [ProducesResponseType(typeof(List<SecureChat.Api.DTOs.ConversationDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetRecentConversations()
    {
        var list = await _conversations.GetRecentConversationsAsync(GetCurrentUserId());
        return Ok(list);
    }

    [HttpGet("{conversationId:guid}/messages")]
    [ProducesResponseType(typeof(SecureChat.Api.DTOs.PagedMessagesDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetMessages(Guid conversationId, [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
    {
        var result = await _messages.GetMessagesAsync(GetCurrentUserId(), conversationId, page, pageSize);
        if (result is null)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied to this conversation." });
        }
        return Ok(result);
    }

    [HttpGet("{conversationId:guid}/window")]
    [ProducesResponseType(typeof(SecureChat.Api.DTOs.MessageWindowDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetMessageWindow(Guid conversationId, [FromQuery] int? pageSize)
    {
        var window = await _messages.GetOrLoadWindowAsync(GetCurrentUserId(), conversationId, pageSize);
        if (window is null)
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied to this conversation." });

        return Ok(window);
    }

    [HttpGet("{conversationId:guid}/window/older")]
    [ProducesResponseType(typeof(SecureChat.Api.DTOs.MessageWindowDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> LoadOlderMessages(Guid conversationId, [FromQuery] int? pageSize)
    {
        var window = await _messages.LoadOlderIntoWindowAsync(GetCurrentUserId(), conversationId, pageSize);
        if (window is null)
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied to this conversation." });

        return Ok(window);
    }

    [HttpGet("{conversationId:guid}/window/stats")]
    [ProducesResponseType(typeof(SecureChat.Api.DTOs.DequeStatsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetMessageWindowStats(Guid conversationId)
    {
        var stats = await _messages.GetWindowStatsAsync(GetCurrentUserId(), conversationId);
        if (stats is null)
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied to this conversation." });

        return Ok(stats);
    }

    [HttpDelete("{conversationId:guid}/window")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public IActionResult CloseMessageWindow(Guid conversationId)
    {
        _messages.CloseWindow(GetCurrentUserId(), conversationId);
        return NoContent();
    }

    [HttpGet("cache-stats")]
    [EndpointSummary("Get recent-conversation cache statistics")]
    [EndpointDescription("Returns the authenticated user's LRU cache capacity, metrics, cached conversation count, and most-recent-first conversation IDs.")]
    [ProducesResponseType(typeof(CacheStatsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public IActionResult GetMyCacheStats()
    {
        return Ok(_cache.GetStats(GetCurrentUserId()));
    }

    private int GetCurrentUserId()
    {
        return int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    }
}