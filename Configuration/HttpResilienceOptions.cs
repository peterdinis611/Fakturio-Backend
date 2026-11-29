namespace Fakturio.Api.Configuration;

/// <summary>Polly-backed HttpClient resilience (via Microsoft.Extensions.Http.Resilience).</summary>
public sealed class HttpResilienceOptions
{
    public const string SectionName = "HttpResilience";

    public bool Enabled { get; set; } = true;

    /// <summary>Per-attempt timeout (seconds).</summary>
    public int AttemptTimeoutSeconds { get; set; } = 8;

    /// <summary>Total budget across retries (seconds). Keep below typical HttpClient.Timeout.</summary>
    public int TotalTimeoutSeconds { get; set; } = 20;

    public int MaxRetryAttempts { get; set; } = 2;

    public int RetryDelayMilliseconds { get; set; } = 200;

    /// <summary>Circuit breaker sampling window (seconds).</summary>
    public int CircuitBreakerSamplingSeconds { get; set; } = 30;

    public double CircuitBreakerFailureRatio { get; set; } = 0.5;

    public int CircuitBreakerMinimumThroughput { get; set; } = 5;

    public int CircuitBreakerBreakSeconds { get; set; } = 15;
}
