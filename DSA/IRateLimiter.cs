namespace SecureChat.Api.DSA;

public sealed record RateLimitPolicy(int Capacity, double RefillTokensPerSecond);

public sealed record RateLimitResult(bool Allowed, int RetryAfterSeconds);

public interface IRateLimiter
{
    RateLimitResult AllowRequest(string bucketName, string clientKey, RateLimitPolicy policy);
}