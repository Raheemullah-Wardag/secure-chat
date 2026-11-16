using System.ComponentModel.DataAnnotations;

namespace SecureChat.Api.DTOs;

public sealed record RegisterRequest
{
    [Required, StringLength(50, MinimumLength = 3)]
    public required string Username { get; init; }

    [Required, EmailAddress, StringLength(254)]
    public required string Email { get; init; }

    [Required, StringLength(72, MinimumLength = 8)]
    public required string Password { get; init; }
}

public sealed record LoginRequest
{
    [Required, StringLength(254)]
    public required string UsernameOrEmail { get; init; }

    [Required, StringLength(72)]
    public required string Password { get; init; }
}

public sealed record AuthResponse(
    int UserId,
    string Username,
    string Email,
    string Role,
    string Token,
    DateTimeOffset ExpiresAt);

public enum AuthStatus
{
    Success,
    Conflict,
    Unauthorized,
    RateLimited
}

public sealed record ServiceResult<T>(
    AuthStatus Status,
    T? Data = default,
    string? ErrorMessage = null,
    int? RetryAfterSeconds = null);