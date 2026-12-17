using MedicalCenter.Api.Security;
using MedicalCenter.Application.Eligibility;

using Microsoft.Extensions.Options;

namespace MedicalCenter.Api.Eligibility;

/// <summary>
/// Runs <see cref="EligibilityReconciliationService"/> every <see cref="EligibilityReconciliationOptions.Interval"/>,
/// each pass in its own system-user scope (ADR-0004). Safe on several API instances: rows are claimed with
/// <c>FOR UPDATE SKIP LOCKED</c> and leased, so no two instances process the same hold.
/// </summary>
internal sealed partial class EligibilityReconciliationWorker(
    IServiceProvider services,
    IOptions<EligibilityReconciliationOptions> options,
    TimeProvider time,
    ILogger<EligibilityReconciliationWorker> logger) : BackgroundService
{
    /// <summary>One pass, in a fresh system scope. Tests call this instead of waiting on the timer.</summary>
    public async Task<ReconciliationResult> RunOnceAsync(CancellationToken cancellationToken)
    {
        var scope = services.CreateSystemScope();
        await using (scope.ConfigureAwait(false))
        {
            var result = await scope.ServiceProvider.GetRequiredService<EligibilityReconciliationService>()
                .RunOnceAsync(cancellationToken).ConfigureAwait(false);
            if (result != new ReconciliationResult())
            {
                LogPass(logger, result.Confirmed, result.Rejected, result.Expired, result.StillPending, result.Skipped);
            }

            return result;
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled)
        {
            LogDisabled(logger);
            return;
        }

        using var timer = new PeriodicTimer(options.Value.Interval, time);
        do
        {
            try
            {
                await RunOnceAsync(stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
#pragma warning disable CA1031 // One failed pass (database restart, ...) must not stop the worker for good.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                LogPassFailed(logger, ex);
            }
        }
        while (await WaitAsync(timer, stoppingToken).ConfigureAwait(false));
    }

    private static async Task<bool> WaitAsync(PeriodicTimer timer, CancellationToken stoppingToken)
    {
        try
        {
            return await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Eligibility pass: {Confirmed} confirmed, {Rejected} rejected, {Expired} expired, {StillPending} still pending, {Skipped} skipped")]
    private static partial void LogPass(ILogger logger, int confirmed, int rejected, int expired, int stillPending, int skipped);

    [LoggerMessage(Level = LogLevel.Error, Message = "Eligibility pass failed; retrying at the next interval")]
    private static partial void LogPassFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Eligibility reconciliation worker is disabled by configuration")]
    private static partial void LogDisabled(ILogger logger);
}
