using System.ComponentModel.DataAnnotations;

namespace MedicalCenter.Infrastructure.Eligibility;

/// <summary>
/// The insurer's address and the resilience pipeline around it (section <c>Eligibility</c>, ADR-0004), validated at
/// start-up. Defaults are the ADR's table; review them against the load test.
/// </summary>
public sealed class EligibilityOptions : IValidatableObject
{
    public const string SectionName = "Eligibility";

    [Required]
    public Uri? BaseUrl { get; set; }

    /// <summary>Outermost: the most a caller waits, retries included, before falling back to Pending.</summary>
    [Range(typeof(TimeSpan), "00:00:00.100", "00:00:30")]
    public TimeSpan TotalTimeout { get; set; } = TimeSpan.FromSeconds(4);

    /// <summary>Innermost: cuts off one slow call so there is room to retry within the total.</summary>
    [Range(typeof(TimeSpan), "00:00:00.050", "00:00:30")]
    public TimeSpan AttemptTimeout { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>Retries after the first call (Polly needs at least one).</summary>
    [Range(1, 5)]
    public int MaxRetryAttempts { get; set; } = 2;

    /// <summary>Base of the exponential backoff (with jitter). A 429's <c>Retry-After</c> takes precedence.</summary>
    [Range(typeof(TimeSpan), "00:00:00", "00:00:05")]
    public TimeSpan RetryBaseDelay { get; set; } = TimeSpan.FromMilliseconds(200);

    /// <summary>The circuit opens when at least this share of calls fail in the sampling window...</summary>
    [Range(0.01, 1.0)]
    public double CircuitBreakerFailureRatio { get; set; } = 0.5;

    [Range(typeof(TimeSpan), "00:00:00.500", "00:10:00")]
    public TimeSpan CircuitBreakerSamplingDuration { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>...and the window saw at least this many calls.</summary>
    [Range(2, 10_000)]
    public int CircuitBreakerMinimumThroughput { get; set; } = 10;

    /// <summary>How long an open circuit answers at once (as Unknown) before letting a trial call through.</summary>
    [Range(typeof(TimeSpan), "00:00:00.500", "00:10:00")]
    public TimeSpan CircuitBreakerBreakDuration { get; set; } = TimeSpan.FromSeconds(30);

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (AttemptTimeout > TotalTimeout)
        {
            yield return new ValidationResult(
                "AttemptTimeout must not exceed TotalTimeout.",
                [nameof(AttemptTimeout), nameof(TotalTimeout)]);
        }

        if (BaseUrl is { IsAbsoluteUri: false } || BaseUrl is { Scheme: not ("http" or "https") })
        {
            yield return new ValidationResult("BaseUrl must be an absolute http(s) URL.", [nameof(BaseUrl)]);
        }
    }
}
