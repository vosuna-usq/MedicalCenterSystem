using MedicalCenter.Application.Abstractions;
using MedicalCenter.Application.Appointments;
using MedicalCenter.Domain.Appointments;

using Microsoft.Extensions.Logging;

namespace MedicalCenter.Application.Eligibility;

/// <summary>
/// One pass of the eligibility reconciliation (ADR-0004): expires lapsed holds, so no slot stays blocked even if the
/// insurer never answers (closes OI-16), then re-checks the other pending holds with the insurer. Runs as the system
/// user; the hosted worker calls it on a timer, tests call it directly.
/// </summary>
public sealed partial class EligibilityReconciliationService(
    IAppointmentRepository appointments,
    IEligibilityClient eligibility,
    ICurrentUser currentUser,
    TimeProvider time,
    EligibilityReconciliationOptions options,
    ILogger<EligibilityReconciliationService> logger)
{
    public async Task<ReconciliationResult> RunOnceAsync(CancellationToken cancellationToken)
    {
        // The worker must see every location's holds; a request scope would see none or one, and silently do nothing.
        if (!currentUser.IsSystem)
        {
            throw new InvalidOperationException("Eligibility reconciliation must run as the system user.");
        }

        var expired = await appointments.ExpireLapsedHoldsAsync(time.GetUtcNow(), options.BatchSize, cancellationToken)
            .ConfigureAwait(false);
        foreach (var appointment in expired)
        {
            LogTransition(logger, appointment.Id, AppointmentStatus.Expired, EligibilityOutcome.Unknown);
        }

        var claimed = await appointments.ClaimPendingChecksAsync(
            time.GetUtcNow(), options.Interval, options.BatchSize, cancellationToken).ConfigureAwait(false);

        // The insurer calls run in parallel, outside any transaction; the transitions are then saved one by one,
        // because the scope's DbContext is not thread-safe.
        var outcomes = new EligibilityOutcome[claimed.Count];
        await Parallel.ForAsync(
            0,
            claimed.Count,
            new ParallelOptions { MaxDegreeOfParallelism = options.MaxParallelChecks, CancellationToken = cancellationToken },
            async (i, ct) => outcomes[i] = await CheckAsync(claimed[i], ct).ConfigureAwait(false))
            .ConfigureAwait(false);

        var result = new ReconciliationResult { Expired = expired.Count };
        for (var i = 0; i < claimed.Count; i++)
        {
            var status = await ResolveAsync(claimed[i].AppointmentId, outcomes[i], cancellationToken).ConfigureAwait(false);
            result = status switch
            {
                AppointmentStatus.Confirmed => result with { Confirmed = result.Confirmed + 1 },
                AppointmentStatus.Rejected => result with { Rejected = result.Rejected + 1 },
                AppointmentStatus.Expired => result with { Expired = result.Expired + 1 },
                AppointmentStatus.PendingEligibility => result with { StillPending = result.StillPending + 1 },
                _ => result with { Skipped = result.Skipped + 1 },
            };
        }

        return result;
    }

    /// <summary>
    /// One hold's insurer call. Whatever goes wrong with it (a blank medical ID, a bug in the client) leaves that hold
    /// Unknown and logged, so it never fails the pass for the rest of the batch. Only shutdown stops the pass.
    /// </summary>
    private async Task<EligibilityOutcome> CheckAsync(PendingEligibilityCheck check, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(check.MedicalId))
        {
            LogCheckFailed(logger, check.AppointmentId, null);
            return EligibilityOutcome.Unknown;
        }

        try
        {
            return await eligibility.CheckAsync(check.MedicalId, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
#pragma warning disable CA1031 // Isolate one hold's failure from the others in the batch.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogCheckFailed(logger, check.AppointmentId, ex);
            return EligibilityOutcome.Unknown;
        }
    }

    /// <summary>Applies the outcome to a fresh, tracked copy. Returns the status reached, or null if skipped.</summary>
    private async Task<AppointmentStatus?> ResolveAsync(Guid appointmentId, EligibilityOutcome outcome, CancellationToken cancellationToken)
    {
        var appointment = await appointments.FindAsync(appointmentId, cancellationToken).ConfigureAwait(false);
        if (appointment is not { Status: AppointmentStatus.PendingEligibility })
        {
            // Cancelled by the patient (or resolved otherwise) while the insurer was being asked.
            LogSkipped(logger, appointmentId, appointment?.Status);
            return null;
        }

        EligibilityTransitions.Apply(appointment, outcome, time.GetUtcNow());
        if (!await appointments.TrySaveTransitionAsync(appointment, cancellationToken).ConfigureAwait(false))
        {
            LogSkipped(logger, appointmentId, null);
            return null;
        }

        LogTransition(logger, appointment.Id, appointment.Status, outcome);
        return appointment.Status;
    }

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Eligibility worker: appointment {AppointmentId} is now {Status} (insurer outcome {Outcome})")]
    private static partial void LogTransition(ILogger logger, Guid appointmentId, AppointmentStatus status, EligibilityOutcome outcome);

    [LoggerMessage(Level = LogLevel.Error,
        Message = "Eligibility worker: checking appointment {AppointmentId} failed (no medical ID, or an unexpected error); left pending")]
    private static partial void LogCheckFailed(ILogger logger, Guid appointmentId, Exception? exception);

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Eligibility worker: appointment {AppointmentId} changed meanwhile (status {Status}); left as it is")]
    private static partial void LogSkipped(ILogger logger, Guid appointmentId, AppointmentStatus? status);
}

/// <summary>What one reconciliation pass did.</summary>
public sealed record ReconciliationResult
{
    public int Confirmed { get; init; }
    public int Rejected { get; init; }
    public int Expired { get; init; }
    public int StillPending { get; init; }
    public int Skipped { get; init; }
}
