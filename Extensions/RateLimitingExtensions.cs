using System.Security.Claims;
using System.Threading.RateLimiting;
using Fakturio.Api.Configuration;
using Fakturio.Api.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StackExchange.Redis;

namespace Fakturio.Api.Extensions;

public static class RateLimitingExtensions
{
    public const string AuthPolicy = "auth";
    public const string ApiPolicy = "api";
    public const string PublicPolicy = "public";
    public const string IntegrationsPolicy = "integrations";
    public const string PasswordPolicy = "password";

    public static IServiceCollection AddFakturioRateLimiting(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.Configure<RateLimitingOptions>(configuration.GetSection(RateLimitingOptions.SectionName));
        var opts = configuration.GetSection(RateLimitingOptions.SectionName).Get<RateLimitingOptions>()
            ?? new RateLimitingOptions();

        if (opts is { Enabled: true, UseRedis: true })
        {
            var redisConnection = FirstNonEmpty(
                configuration["RateLimiting:RedisConnection"],
                configuration["Cache:RedisConnection"],
                configuration.GetConnectionString("Redis"));
            if (!string.IsNullOrWhiteSpace(redisConnection))
            {
                services.TryAddSingleton<IConnectionMultiplexer>(_ =>
                    ConnectionMultiplexer.Connect(redisConnection));
            }
        }

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = async (context, cancellationToken) =>
            {
                var response = context.HttpContext.Response;
                response.StatusCode = StatusCodes.Status429TooManyRequests;

                int? retryAfterSeconds = null;
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    retryAfterSeconds = Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds));
                    response.Headers.RetryAfter = retryAfterSeconds.Value.ToString();
                    response.Headers["X-RateLimit-Reset"] = DateTimeOffset.UtcNow
                        .AddSeconds(retryAfterSeconds.Value)
                        .ToUnixTimeSeconds()
                        .ToString();
                }

                var policy = ResolvePolicyName(context.HttpContext);
                if (policy is not null && TryGetPermitLimit(opts, policy, out var limit))
                {
                    response.Headers["X-RateLimit-Limit"] = limit.ToString();
                    response.Headers["X-RateLimit-Remaining"] = "0";
                }

                var detail = retryAfterSeconds is { } s
                    ? $"Príliš veľa požiadaviek. Skús znova o {s} s."
                    : "Príliš veľa požiadaviek. Skús znova o chvíľu.";

                await response.WriteAsJsonAsync(
                    new
                    {
                        type = $"https://httpstatuses.com/{StatusCodes.Status429TooManyRequests}",
                        title = "Príliš veľa požiadaviek",
                        status = StatusCodes.Status429TooManyRequests,
                        detail,
                        code = "rate_limited",
                        retryAfterSeconds,
                        instance = context.HttpContext.Request.Path.Value,
                    },
                    cancellationToken);
            };

            if (!opts.Enabled)
            {
                options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(_ =>
                    RateLimitPartition.GetNoLimiter("off"));
                options.AddPolicy(AuthPolicy, _ => RateLimitPartition.GetNoLimiter("off-auth"));
                options.AddPolicy(ApiPolicy, _ => RateLimitPartition.GetNoLimiter("off-api"));
                options.AddPolicy(PublicPolicy, _ => RateLimitPartition.GetNoLimiter("off-public"));
                options.AddPolicy(IntegrationsPolicy, _ => RateLimitPartition.GetNoLimiter("off-integrations"));
                options.AddPolicy(PasswordPolicy, _ => RateLimitPartition.GetNoLimiter("off-password"));
                return;
            }

            // Auth / password: strict sliding, no queue (abuse protection).
            options.AddPolicy(AuthPolicy, httpContext =>
                CreateSlidingOrRedis(
                    httpContext,
                    opts,
                    $"auth:{GetPartitionKey(httpContext)}",
                    Math.Max(1, opts.AuthPermitLimit),
                    Math.Max(1, opts.AuthWindowSeconds),
                    queueLimit: 0));

            options.AddPolicy(PasswordPolicy, httpContext =>
                CreateSlidingOrRedis(
                    httpContext,
                    opts,
                    $"password:{GetClientIp(httpContext)}",
                    Math.Max(1, opts.PasswordPermitLimit),
                    Math.Max(1, opts.PasswordWindowSeconds),
                    queueLimit: 0));

            options.AddPolicy(PublicPolicy, httpContext =>
                CreateSlidingOrRedis(
                    httpContext,
                    opts,
                    $"public:{GetClientIp(httpContext)}",
                    Math.Max(1, opts.PublicPermitLimit),
                    Math.Max(1, opts.PublicWindowSeconds),
                    queueLimit: 0));

            // API + integrations: token bucket + short queue for SPA bursts / double-clicks.
            options.AddPolicy(ApiPolicy, httpContext =>
                CreateApiOrRedis(
                    httpContext,
                    opts,
                    $"api:{GetPartitionKey(httpContext)}",
                    Math.Max(1, opts.ApiPermitLimit),
                    Math.Max(1, opts.ApiWindowSeconds),
                    Math.Max(1, opts.ApiBurstLimit),
                    Math.Max(0, opts.ApiQueueLimit)));

            options.AddPolicy(IntegrationsPolicy, httpContext =>
                CreateApiOrRedis(
                    httpContext,
                    opts,
                    $"integrations:{GetPartitionKey(httpContext)}",
                    Math.Max(1, opts.IntegrationsPermitLimit),
                    Math.Max(1, opts.IntegrationsWindowSeconds),
                    Math.Max(1, opts.IntegrationsBurstLimit),
                    Math.Max(0, opts.IntegrationsQueueLimit)));
        });

        return services;
    }

    private static RateLimitPartition<string> CreateSlidingOrRedis(
        HttpContext httpContext,
        RateLimitingOptions opts,
        string partitionKey,
        int permitLimit,
        int windowSeconds,
        int queueLimit)
    {
        if (TryRedis(httpContext, opts, partitionKey, permitLimit, windowSeconds, out var redis))
            return redis;

        return SlidingPartition(partitionKey, permitLimit, windowSeconds, queueLimit);
    }

    private static RateLimitPartition<string> CreateApiOrRedis(
        HttpContext httpContext,
        RateLimitingOptions opts,
        string partitionKey,
        int permitLimit,
        int windowSeconds,
        int burstLimit,
        int queueLimit)
    {
        if (TryRedis(httpContext, opts, partitionKey, permitLimit, windowSeconds, out var redis))
            return redis;

        return TokenBucketPartition(partitionKey, permitLimit, windowSeconds, burstLimit, queueLimit);
    }

    private static bool TryRedis(
        HttpContext httpContext,
        RateLimitingOptions opts,
        string partitionKey,
        int permitLimit,
        int windowSeconds,
        out RateLimitPartition<string> partition)
    {
        partition = default!;
        if (!opts.UseRedis)
            return false;

        var mux = httpContext.RequestServices.GetService<IConnectionMultiplexer>();
        if (mux is null)
            return false;

        var window = TimeSpan.FromSeconds(windowSeconds);
        partition = RateLimitPartition.Get(
            partitionKey,
            key => new RedisFixedWindowRateLimiter(mux, key, permitLimit, window));
        return true;
    }

    private static RateLimitPartition<string> SlidingPartition(
        string partitionKey,
        int permitLimit,
        int windowSeconds,
        int queueLimit)
    {
        var window = TimeSpan.FromSeconds(windowSeconds);
        var segments = Math.Clamp(windowSeconds / 10, 2, 12);

        return RateLimitPartition.GetSlidingWindowLimiter(
            partitionKey,
            _ => new SlidingWindowRateLimiterOptions
            {
                PermitLimit = permitLimit,
                Window = window,
                SegmentsPerWindow = segments,
                QueueLimit = queueLimit,
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                AutoReplenishment = true,
            });
    }

    /// <summary>
    /// Token bucket: burst up to <paramref name="burstLimit"/>, then refill
    /// <c>permitLimit / windowSeconds</c> tokens per second (min 1/s).
    /// </summary>
    private static RateLimitPartition<string> TokenBucketPartition(
        string partitionKey,
        int permitLimit,
        int windowSeconds,
        int burstLimit,
        int queueLimit)
    {
        var tokensPerSecond = Math.Max(1, (int)Math.Ceiling(permitLimit / (double)Math.Max(1, windowSeconds)));
        var tokenLimit = Math.Max(burstLimit, tokensPerSecond);

        return RateLimitPartition.GetTokenBucketLimiter(
            partitionKey,
            _ => new TokenBucketRateLimiterOptions
            {
                TokenLimit = tokenLimit,
                TokensPerPeriod = tokensPerSecond,
                ReplenishmentPeriod = TimeSpan.FromSeconds(1),
                QueueLimit = queueLimit,
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                AutoReplenishment = true,
            });
    }

    /// <summary>
    /// Authenticated traffic partitions by user id; anonymous by remote IP
    /// (after UseForwardedHeaders — never raw X-Forwarded-For).
    /// </summary>
    public static string GetPartitionKey(HttpContext httpContext)
    {
        var sub = httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? httpContext.User.FindFirstValue("sub");
        if (!string.IsNullOrWhiteSpace(sub))
            return $"user:{sub}";

        return $"ip:{GetClientIp(httpContext)}";
    }

    public static string GetClientIp(HttpContext httpContext) =>
        httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    public static string? ResolvePolicyName(HttpContext httpContext)
    {
        var endpoint = httpContext.GetEndpoint();
        var enable = endpoint?.Metadata.GetMetadata<EnableRateLimitingAttribute>();
        return enable?.PolicyName;
    }

    public static bool TryGetPermitLimit(RateLimitingOptions opts, string policy, out int limit)
    {
        limit = policy switch
        {
            AuthPolicy => opts.AuthPermitLimit,
            ApiPolicy => Math.Max(opts.ApiPermitLimit, opts.ApiBurstLimit),
            PublicPolicy => opts.PublicPermitLimit,
            IntegrationsPolicy => Math.Max(opts.IntegrationsPermitLimit, opts.IntegrationsBurstLimit),
            PasswordPolicy => opts.PasswordPermitLimit,
            _ => 0,
        };
        return limit > 0;
    }

    private static string? FirstNonEmpty(params string?[] values)
    {
        foreach (var value in values)
        {
            if (!string.IsNullOrWhiteSpace(value))
                return value;
        }

        return null;
    }
}
