using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SecureChat.Api.DTOs;
using SecureChat.Api.Services;

namespace SecureChat.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/[controller]")]
public class WebRtcController : ControllerBase
{
    private readonly IConfiguration _config;
    private readonly IPresenceTracker _presence;

    public WebRtcController(IConfiguration config, IPresenceTracker presence)
    {
        _config = config;
        _presence = presence;
    }

    [HttpGet("ice-servers")]
    [ProducesResponseType(typeof(List<IceServerDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public IActionResult GetIceServers()
    {
        var servers = _config.GetSection("WebRtc:IceServers").Get<List<IceServerDto>>()
            ?? new List<IceServerDto>
            {
                new IceServerDto { Urls = new[] { "stun:stun.l.google.com:19302" } }
            };

        return Ok(servers);
    }

    [HttpGet("presence/{userId:int}")]
    [ProducesResponseType(typeof(UserPresenceDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public ActionResult<UserPresenceDto> CheckOnline(int userId)
    {
        return Ok(new UserPresenceDto(userId, _presence.IsOnline(userId)));
    }

    [HttpGet("presence")]
    [ProducesResponseType(typeof(List<int>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public ActionResult<List<int>> GetOnlineUsers()
    {
        return Ok(_presence.GetOnlineUserIds().ToList());
    }
}