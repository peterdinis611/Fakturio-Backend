using Fakturio.Api.Configuration;
using Microsoft.Extensions.Http.Resilience;

namespace Fakturio.Api.Extensions;

public static class HttpResilienceExtensions
{
    /// <summary>
    /// Applies Polly-backed standard resilience (retry, timeout, circuit breaker)
    /// to all <see cref="IHttpClientFactory"/> clients via <c>ConfigureHttpClientDefaults</c>.
    /// Sensitive clients (resend, turnstile) get timeout/CB without retries to avoid duplicate side-effects.
    /// </summary>
    public static IServiceCollection AddOutboundHttpResilience(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.Configure<HttpResilienceOptions>(
            configuration.GetSection(HttpResilienceOptions.SectionName));

        var opts = configuration.GetSection(HttpResilienceOptions.SectionName)
            .Get<HttpResilienceOptions>() ?? new HttpResilienceOptions();

        if (!opts.Enabled)
            return services;

        services.ConfigureHttpClientDefaults(builder =>
        {
            builder.AddStandardResilienceHandler(options => ApplyStandard(options, opts, allowRetries: true));
        });

#pragma warning disable EXTEXP0001 // RemoveAllResilienceHandlers is experimental but required to override defaults
        // Named overrides — remove default stack, re-add without retries (avoid duplicate emails / captcha spam).
        services.AddHttpClient("resend")
            .RemoveAllResilienceHandlers()
            .AddStandardResilienceHandler(options => ApplyStandard(options, opts, allowRetries: false));

        services.AddHttpClient("turnstile")
            .RemoveAllResilienceHandlers()
            .AddStandardResilienceHandler(options => ApplyStandard(options, opts, allowRetries: false));
#pragma warning restore EXTEXP0001

        return services;
    }

    private static void ApplyStandard(
        HttpStandardResilienceOptions options,
        HttpResilienceOptions opts,
        bool allowRetries)
    {
        var attempt = TimeSpan.FromSeconds(Math.Clamp(opts.AttemptTimeoutSeconds, 2, 60));
        var total = TimeSpan.FromSeconds(Math.Clamp(opts.TotalTimeoutSeconds, 5, 120));
        if (total <= attempt)
            total = attempt + TimeSpan.FromSeconds(2);

        options.AttemptTimeout.Timeout = attempt;
        options.TotalRequestTimeout.Timeout = total;

        // Validator requires MaxRetryAttempts >= 1; disable retries via ShouldHandle instead.
        options.Retry.MaxRetryAttempts = allowRetries
            ? Math.Clamp(opts.MaxRetryAttempts, 1, 5)
            : 1;
        options.Retry.Delay = TimeSpan.FromMilliseconds(
            Math.Clamp(opts.RetryDelayMilliseconds, 50, 5_000));
        if (!allowRetries)
            options.Retry.ShouldHandle = static _ => ValueTask.FromResult(false);

        options.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(
            Math.Clamp(opts.CircuitBreakerSamplingSeconds, 10, 120));
        // SamplingDuration must be at least 2× AttemptTimeout for the pipeline validator.
        if (options.CircuitBreaker.SamplingDuration < attempt * 2)
            options.CircuitBreaker.SamplingDuration = attempt * 2;

        options.CircuitBreaker.FailureRatio = Math.Clamp(opts.CircuitBreakerFailureRatio, 0.1, 1.0);
        options.CircuitBreaker.MinimumThroughput = Math.Clamp(opts.CircuitBreakerMinimumThroughput, 2, 100);
        options.CircuitBreaker.BreakDuration = TimeSpan.FromSeconds(
            Math.Clamp(opts.CircuitBreakerBreakSeconds, 5, 120));
    }
}
