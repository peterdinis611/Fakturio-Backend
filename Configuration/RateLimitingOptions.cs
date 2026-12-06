namespace Fakturio.Api.Configuration;

public sealed class RateLimitingOptions
{
    public const string SectionName = "RateLimiting";

    public bool Enabled { get; set; } = true;

    /// <summary>
    /// When true and Redis is reachable, policies use a Redis fixed window
    /// (shared across instances). Falls back to in-memory limiters otherwise.
    /// </summary>
    public bool UseRedis { get; set; }

    /// <summary>Optional override; otherwise Cache:RedisConnection / ConnectionStrings:Redis.</summary>
    public string? RedisConnection { get; set; }

    public int AuthPermitLimit { get; set; } = 10;
    public int AuthWindowSeconds { get; set; } = 60;

    /// <summary>Steady refill rate for authenticated API (tokens per window).</summary>
    public int ApiPermitLimit { get; set; } = 180;
    public int ApiWindowSeconds { get; set; } = 60;

    /// <summary>
    /// Burst capacity for API token bucket (page loads fire many parallel GETs).
    /// Ignored when Redis fixed-window is active.
    /// </summary>
    public int ApiBurstLimit { get; set; } = 45;

    /// <summary>
    /// Short in-memory queue so rapid clicks wait instead of hard 429.
    /// Redis path does not queue.
    /// </summary>
    public int ApiQueueLimit { get; set; } = 8;

    public int PublicPermitLimit { get; set; } = 60;
    public int PublicWindowSeconds { get; set; } = 60;

    public int IntegrationsPermitLimit { get; set; } = 40;
    public int IntegrationsWindowSeconds { get; set; } = 60;

    /// <summary>
    /// Burst for registry / Peppol / FX lookups (SPA may fan out).
    /// </summary>
    public int IntegrationsBurstLimit { get; set; } = 15;

    public int IntegrationsQueueLimit { get; set; } = 4;

    /// <summary>HIBP password-check — tighter than general integrations.</summary>
    public int PasswordPermitLimit { get; set; } = 5;
    public int PasswordWindowSeconds { get; set; } = 60;
}
