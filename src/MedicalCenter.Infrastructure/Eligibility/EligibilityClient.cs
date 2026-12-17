using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using MedicalCenter.Application.Eligibility;

using Microsoft.Extensions.Logging;

using Polly.CircuitBreaker;
using Polly.Timeout;

namespace MedicalCenter.Infrastructure.Eligibility;

/// <summary>
/// The insurer behind the resilience pipeline registered by <see cref="EligibilityRegistration.AddEligibilityClient"/>.
/// Every failure the pipeline gives up on becomes <see cref="EligibilityOutcome.Unknown"/>; nothing but the caller's
/// own cancellation escapes. The medical ID is never logged.
/// </summary>
internal sealed partial class EligibilityClient(HttpClient http, ILogger<EligibilityClient> logger) : IEligibilityClient
{
    public async Task<EligibilityOutcome> CheckAsync(string medicalId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(medicalId);
        var started = Stopwatch.GetTimestamp();
        try
        {
            using var response = await http.PostAsJsonAsync("eligibility", new EligibilityRequest(medicalId), cancellationToken)
                .ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                var elapsedMs = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                LogFailedStatus(logger, response.StatusCode, elapsedMs);
                return EligibilityOutcome.Unknown;
            }

            var body = await response.Content.ReadFromJsonAsync<EligibilityResponse>(cancellationToken).ConfigureAwait(false);
            if (body?.Eligible is not { } eligible)
            {
                var elapsedMs = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                LogUnreadable(logger, elapsedMs, null);
                return EligibilityOutcome.Unknown;
            }

            var outcome = eligible ? EligibilityOutcome.Eligible : EligibilityOutcome.NotEligible;
            var answeredMs = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            LogAnswered(logger, outcome, answeredMs);
            return outcome;
        }
        catch (BrokenCircuitException)
        {
            LogCircuitOpen(logger);
            return EligibilityOutcome.Unknown;
        }
        catch (TimeoutRejectedException)
        {
            var elapsedMs = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            LogTimedOut(logger, elapsedMs);
            return EligibilityOutcome.Unknown;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // HttpClient's own timeout, should it ever be shorter than the pipeline's.
            var elapsedMs = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            LogTimedOut(logger, elapsedMs);
            return EligibilityOutcome.Unknown;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or NotSupportedException)
        {
            // Connection refused or reset, DNS failure, or a body that isn't the expected JSON.
            var elapsedMs = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            LogUnreadable(logger, elapsedMs, ex);
            return EligibilityOutcome.Unknown;
        }
    }

    private sealed record EligibilityRequest(string MedicalId);

    private sealed record EligibilityResponse(bool? Eligible);

    [LoggerMessage(Level = LogLevel.Information, Message = "Insurer answered {Outcome} in {ElapsedMs:F0} ms")]
    private static partial void LogAnswered(ILogger logger, EligibilityOutcome outcome, double elapsedMs);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Insurer failed with {StatusCode} after retries ({ElapsedMs:F0} ms): outcome Unknown")]
    private static partial void LogFailedStatus(ILogger logger, HttpStatusCode statusCode, double elapsedMs);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Insurer timed out after {ElapsedMs:F0} ms: outcome Unknown")]
    private static partial void LogTimedOut(ILogger logger, double elapsedMs);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Insurer circuit is open: outcome Unknown without calling")]
    private static partial void LogCircuitOpen(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Insurer unreachable or answer unreadable ({ElapsedMs:F0} ms): outcome Unknown")]
    private static partial void LogUnreadable(ILogger logger, double elapsedMs, Exception? exception);
}
