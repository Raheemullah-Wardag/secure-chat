using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using SecureChat.Api.Data;
using SecureChat.Api.DSA;
using SecureChat.Api.DTOs;
using SecureChat.Api.Models;

namespace SecureChat.Api.Services;

public class AuthService : IAuthService
{
    private readonly AppDbContext _db;
    private readonly IConfiguration _config;
    private readonly IRateLimiter _rateLimiter;

    // Small bucket capacity for AuthService to prevent brute-force attacks:
    // Max 5 burst attempts, refills 1 token every 12 seconds (~5 attempts/min).
    private static readonly RateLimitPolicy AuthRatePolicy = new(
        Capacity: 4,
        RefillTokensPerSecond: 1.0 / 12.0
    );

    public AuthService(AppDbContext db, IConfiguration config, IRateLimiter rateLimiter)
    {
        _db = db;
        _config = config;
        _rateLimiter = rateLimiter;
    }

    public async Task<ServiceResult<AuthResponse>> RegisterAsync(
        RegisterRequest request,
        string clientIp,
        CancellationToken cancellationToken)
    {
        var limit = _rateLimiter.AllowRequest("auth:register", clientIp, AuthRatePolicy);
        if (!limit.Allowed)
        {
            return new ServiceResult<AuthResponse>(
                AuthStatus.RateLimited,
                ErrorMessage: "Too many registration attempts. Please try again later.",
                RetryAfterSeconds: limit.RetryAfterSeconds
            );
        }

        string normalizedUsername = request.Username.Trim();
        string normalizedEmail = request.Email.Trim().ToLowerInvariant();

        bool exists = await _db.Users.AnyAsync(u =>
            u.Username == normalizedUsername || u.Email == normalizedEmail,
            cancellationToken);

        if (exists)
        {
            return new ServiceResult<AuthResponse>(
                AuthStatus.Conflict,
                ErrorMessage: "Username or email is already registered."
            );
        }

        var user = new User
        {
            Username = normalizedUsername,
            Email = normalizedEmail,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password, workFactor: 11),
            Role = "User"
        };

        _db.Users.Add(user);
        await _db.SaveChangesAsync(cancellationToken);

        return new ServiceResult<AuthResponse>(AuthStatus.Success, GenerateAuthResponse(user));
    }

    public async Task<ServiceResult<AuthResponse>> LoginAsync(
        LoginRequest request,
        string clientIp,
        CancellationToken cancellationToken)
    {
        // Key by IP + Username as specified in proposal Section 5
        string identifier = $"{clientIp}:{request.UsernameOrEmail.Trim().ToLowerInvariant()}";
        var limit = _rateLimiter.AllowRequest("auth:login", identifier, AuthRatePolicy);

        if (!limit.Allowed)
        {
            return new ServiceResult<AuthResponse>(
                AuthStatus.RateLimited,
                ErrorMessage: "Too many login attempts. Account temporarily rate-limited.",
                RetryAfterSeconds: limit.RetryAfterSeconds
            );
        }

        string loginInput = request.UsernameOrEmail.Trim();
        string loginEmail = loginInput.ToLowerInvariant();

        User? user = await _db.Users.FirstOrDefaultAsync(u =>
            u.Username == loginInput || u.Email == loginEmail,
            cancellationToken);

        if (user is null || !BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash))
        {
            return new ServiceResult<AuthResponse>(
                AuthStatus.Unauthorized,
                ErrorMessage: "Invalid credentials."
            );
        }

        return new ServiceResult<AuthResponse>(AuthStatus.Success, GenerateAuthResponse(user));
    }

    private AuthResponse GenerateAuthResponse(User user)
    {
        var jwtSection = _config.GetSection("Jwt");
        string secretKey = jwtSection["Key"] ?? throw new InvalidOperationException("JWT Key missing.");
        string issuer = jwtSection["Issuer"] ?? "SecureChat";
        string audience = jwtSection["Audience"] ?? "SecureChatUsers";
        int expiryMinutes = int.TryParse(jwtSection["ExpiryMinutes"], out int mins) ? mins : 60;

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secretKey));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        DateTimeOffset expiresAt = DateTimeOffset.UtcNow.AddMinutes(expiryMinutes);

        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Name, user.Username),
            new Claim(ClaimTypes.Email, user.Email),
            new Claim(ClaimTypes.Role, user.Role),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: expiresAt.UtcDateTime,
            signingCredentials: creds
        );

        string tokenString = new JwtSecurityTokenHandler().WriteToken(token);

        return new AuthResponse(user.Id, user.Username, user.Email, user.Role, tokenString, expiresAt);
    }
}