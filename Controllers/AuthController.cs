using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SecureChat.Api.DTOs;
using SecureChat.Api.Services;

namespace SecureChat.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public sealed class AuthController(IAuthService authService) : ControllerBase
{
    [AllowAnonymous]
    [HttpPost("register")]
    [ProducesResponseType(typeof(AuthResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<AuthResponse>> Register(
        RegisterRequest request,
        CancellationToken cancellationToken)
    {
        ServiceResult<AuthResponse> result = await authService.RegisterAsync(
            request,
            GetClientIp(),
            cancellationToken);
        return ToActionResult(result);
    }

    [AllowAnonymous]
    [HttpPost("login")]
    [ProducesResponseType(typeof(AuthResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<AuthResponse>> Login(
        LoginRequest request,
        CancellationToken cancellationToken)
    {
        ServiceResult<AuthResponse> result = await authService.LoginAsync(
            request,
            GetClientIp(),
            cancellationToken);
        return ToActionResult(result);
    }

    private string GetClientIp() =>
        HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    private ActionResult<AuthResponse> ToActionResult(ServiceResult<AuthResponse> result)
    {
        return result.Status switch
        {
            AuthStatus.Success when result.Data is not null => Ok(result.Data),
            AuthStatus.Conflict => Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "Conflict",
                Detail = result.ErrorMessage
            }),
            AuthStatus.Unauthorized => Unauthorized(new ProblemDetails
            {
                Status = StatusCodes.Status401Unauthorized,
                Title = "Unauthorized",
                Detail = result.ErrorMessage
            }),
            AuthStatus.RateLimited => RateLimited(result),
            _ => throw new InvalidOperationException($"Unexpected authentication result: {result.Status}.")
        };
    }

    private ActionResult<AuthResponse> RateLimited(ServiceResult<AuthResponse> result)
    {
        int retryAfter = result.RetryAfterSeconds ?? 1;
        Response.Headers["Retry-After"] = retryAfter.ToString();

        return StatusCode(StatusCodes.Status429TooManyRequests, new ProblemDetails
        {
            Status = StatusCodes.Status429TooManyRequests,
            Title = "Too Many Requests",
            Detail = result.ErrorMessage
        });
    }
}