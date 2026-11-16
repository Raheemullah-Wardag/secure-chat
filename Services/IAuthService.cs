using SecureChat.Api.DTOs;

namespace SecureChat.Api.Services;

public interface IAuthService
{
    Task<ServiceResult<AuthResponse>> RegisterAsync(
        RegisterRequest request,
        string clientIp,
        CancellationToken cancellationToken);

    Task<ServiceResult<AuthResponse>> LoginAsync(
        LoginRequest request,
        string clientIp,
        CancellationToken cancellationToken);
}