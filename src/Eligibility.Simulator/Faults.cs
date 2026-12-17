using Microsoft.Extensions.Options;

namespace Eligibility.Simulator;

/// <summary>The simulator's fault profile. Defaults match the insurer described in the brief.</summary>
public sealed record FaultSettings
{
    public const string SectionName = "Faults";

    public const string ValidationMessage =
        "Latencies must satisfy 0 <= min <= max <= 60000 ms; rates must be in [0, 1] and add up to at most 1; Retry-After 0 to 60 s.";

    public int MinLatencyMs { get; init; } = 100;
    public int MaxLatencyMs { get; init; } = 3000;

    /// <summary>Share of requests answered 500.</summary>
    public double ServerErrorRate { get; init; } = 0.2;

    /// <summary>Share of requests answered 429 with <see cref="RetryAfterSeconds"/>.</summary>
    public double TooManyRequestsRate { get; init; } = 0.05;

    public int RetryAfterSeconds { get; init; } = 1;

    /// <summary>Every request is answered 503 at once: an insurer outage.</summary>
    public bool Down { get; init; }

    public bool IsValid() =>
        MinLatencyMs >= 0 && MinLatencyMs <= MaxLatencyMs && MaxLatencyMs <= 60_000
        && ServerErrorRate is >= 0 and <= 1
        && TooManyRequestsRate is >= 0 and <= 1
        && ServerErrorRate + TooManyRequestsRate <= 1
        && RetryAfterSeconds is >= 0 and <= 60;

    public TimeSpan NextLatency() => TimeSpan.FromMilliseconds(Random.Shared.Next(MinLatencyMs, MaxLatencyMs + 1));
}

/// <summary>The fault profile in force: starts from configuration, replaced as a whole by <c>PUT /faults</c>.</summary>
public sealed class FaultState(IOptions<FaultSettings> options)
{
    private FaultSettings current = options.Value;

    public FaultSettings Current
    {
        get => Volatile.Read(ref current);
        set => Volatile.Write(ref current, value);
    }
}

/// <summary>429 with a <c>Retry-After</c> header in seconds, as a rate-limited insurer would answer.</summary>
internal sealed class TooManyRequests(int retryAfterSeconds) : IResult
{
    public Task ExecuteAsync(HttpContext httpContext)
    {
        httpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        httpContext.Response.Headers.RetryAfter = retryAfterSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return Task.CompletedTask;
    }
}
