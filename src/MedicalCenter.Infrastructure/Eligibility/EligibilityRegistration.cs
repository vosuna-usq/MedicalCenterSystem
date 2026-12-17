using MedicalCenter.Application.Eligibility;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;

using Polly;

namespace MedicalCenter.Infrastructure.Eligibility;

public static class EligibilityRegistration
{
    /// <summary>The named <see cref="HttpClient"/> behind <see cref="IEligibilityClient"/>; tests swap its handler.</summary>
    public const string HttpClientName = "eligibility";

    /// <summary>
    /// Registers <see cref="IEligibilityClient"/> as a typed <see cref="HttpClient"/> with the ADR-0004 pipeline, from
    /// outermost to innermost: total timeout, retry (exponential backoff with jitter on 5xx, 408, 429, timeouts and
    /// connection errors, honouring <c>Retry-After</c>), circuit breaker, attempt timeout. The <c>Eligibility</c>
    /// section is validated at start-up.
    /// </summary>
    public static IServiceCollection AddEligibilityClient(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<EligibilityOptions>()
            .Bind(configuration.GetSection(EligibilityOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddHttpClient<IEligibilityClient, EligibilityClient>(HttpClientName, (sp, http) =>
            {
                // A trailing slash keeps a path in the base URL: "https://x/api/v1" + "eligibility" would drop "v1".
                var baseUrl = sp.GetRequiredService<IOptions<EligibilityOptions>>().Value.BaseUrl!.ToString();
                http.BaseAddress = new Uri(baseUrl.EndsWith('/') ? baseUrl : baseUrl + "/");
                // The pipeline's total timeout is the real limit; this only keeps HttpClient out of the way.
                http.Timeout = Timeout.InfiniteTimeSpan;
            })
            .AddResilienceHandler("eligibility-pipeline", (pipeline, context) =>
            {
                var options = context.ServiceProvider.GetRequiredService<IOptions<EligibilityOptions>>().Value;
                pipeline
                    .AddTimeout(options.TotalTimeout)
                    .AddRetry(new HttpRetryStrategyOptions
                    {
                        // The default predicate retries 5xx, 408, 429, HttpRequestException and attempt timeouts.
                        MaxRetryAttempts = options.MaxRetryAttempts,
                        BackoffType = DelayBackoffType.Exponential,
                        UseJitter = true,
                        Delay = options.RetryBaseDelay,
                        ShouldRetryAfterHeader = true,
                    })
                    .AddCircuitBreaker(new HttpCircuitBreakerStrategyOptions
                    {
                        FailureRatio = options.CircuitBreakerFailureRatio,
                        SamplingDuration = options.CircuitBreakerSamplingDuration,
                        MinimumThroughput = options.CircuitBreakerMinimumThroughput,
                        BreakDuration = options.CircuitBreakerBreakDuration,
                    })
                    .AddTimeout(options.AttemptTimeout);
            });

        return services;
    }
}
