using System.Threading.RateLimiting;
using StackExchange.Redis;

namespace Fakturio.Api.RateLimiting;

/// <summary>
/// Process-shared fixed window via Redis INCR+EXPIRE.
/// Partition key must already include policy prefix (e.g. auth:ip:…).
/// </summary>
public sealed class RedisFixedWindowRateLimiter : RateLimiter
{
    private readonly IDatabase _db;
    private readonly string _keyPrefix;
    private readonly int _permitLimit;
    private readonly TimeSpan _window;
    private int _disposed;

    public RedisFixedWindowRateLimiter(
        IConnectionMultiplexer mux,
        string partitionKey,
        int permitLimit,
        TimeSpan window)
    {
        _db = mux.GetDatabase();
        _keyPrefix = $"rl:{partitionKey}";
        _permitLimit = Math.Max(1, permitLimit);
        _window = window <= TimeSpan.Zero ? TimeSpan.FromSeconds(1) : window;
    }

    public override TimeSpan? IdleDuration => null;

    public override RateLimiterStatistics? GetStatistics() => null;

    protected override RateLimitLease AttemptAcquireCore(int permitCount)
    {
        if (permitCount != 1)
            return new RedisLease(false, null);

        return AcquireInternal();
    }

    protected override ValueTask<RateLimitLease> AcquireAsyncCore(
        int permitCount,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (permitCount != 1)
            return ValueTask.FromResult<RateLimitLease>(new RedisLease(false, null));

        return ValueTask.FromResult(AcquireInternal());
    }

    private RateLimitLease AcquireInternal()
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);

        var bucket = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / (long)_window.TotalSeconds;
        var key = $"{_keyPrefix}:{bucket}";

        try
        {
            var count = _db.StringIncrement(key);
            if (count == 1)
                _db.KeyExpire(key, _window + TimeSpan.FromSeconds(1));

            if (count > _permitLimit)
            {
                var retryAfter = TimeSpan.FromSeconds(
                    Math.Max(1, ((bucket + 1) * (long)_window.TotalSeconds) - DateTimeOffset.UtcNow.ToUnixTimeSeconds()));
                return new RedisLease(false, retryAfter);
            }

            return new RedisLease(true, null);
        }
        catch
        {
            // Fail open on Redis outage — prefer availability over hard block.
            return new RedisLease(true, null);
        }
    }

    protected override void Dispose(bool disposing)
    {
        Interlocked.Exchange(ref _disposed, 1);
        base.Dispose(disposing);
    }

    private sealed class RedisLease(bool isAcquired, TimeSpan? retryAfter) : RateLimitLease
    {
        public override bool IsAcquired { get; } = isAcquired;

        public override IEnumerable<string> MetadataNames =>
            retryAfter is null ? Array.Empty<string>() : [MetadataName.RetryAfter.Name];

        public override bool TryGetMetadata(string metadataName, out object? metadata)
        {
            if (retryAfter is not null &&
                string.Equals(metadataName, MetadataName.RetryAfter.Name, StringComparison.Ordinal))
            {
                metadata = retryAfter.Value;
                return true;
            }

            metadata = null;
            return false;
        }
    }
}
