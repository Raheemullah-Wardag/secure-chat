using System.Collections.Concurrent;
using System.Diagnostics;

namespace SecureChat.Api.DSA;

public sealed class TokenBucketRateLimiter : IRateLimiter
{
    private readonly ConcurrentDictionary<string, TokenBucket> _buckets = new();

    public RateLimitResult AllowRequest(string bucketName, string clientKey, RateLimitPolicy policy)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(bucketName);
        ArgumentException.ThrowIfNullOrWhiteSpace(clientKey);
        ArgumentNullException.ThrowIfNull(policy);

        if (policy.Capacity <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(policy), "Capacity must be greater than zero.");
        }

        if (!double.IsFinite(policy.RefillTokensPerSecond) || policy.RefillTokensPerSecond <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(policy), "Refill rate must be a positive finite number.");
        }

        string key = $"{bucketName}:{clientKey}";
        TokenBucket bucket = _buckets.GetOrAdd(key, _ => new TokenBucket(policy.Capacity));
        return bucket.TryConsume(policy);
    }

    private sealed class TokenBucket(int capacity)
    {
        private readonly object _lock = new();
        private double _tokens = capacity;
        private long _lastRefillTimestamp = Stopwatch.GetTimestamp();

        public RateLimitResult TryConsume(RateLimitPolicy policy)
        {
            lock (_lock)
            {
                long now = Stopwatch.GetTimestamp();
                double elapsedSeconds = (double)(now - _lastRefillTimestamp) / Stopwatch.Frequency;
                _tokens = Math.Min(policy.Capacity, _tokens + elapsedSeconds * policy.RefillTokensPerSecond);
                _lastRefillTimestamp = now;

                if (_tokens >= 1)
                {
                    _tokens -= 1;
                    return new RateLimitResult(true, 0);
                }

                int retryAfterSeconds = Math.Max(
                    1,
                    (int)Math.Ceiling((1 - _tokens) / policy.RefillTokensPerSecond));
                return new RateLimitResult(false, retryAfterSeconds);
            }
        }
    }
}