using MedicalCenter.Application.Abstractions;
using MedicalCenter.Application.Common;
using MedicalCenter.Application.Eligibility;
using MedicalCenter.Application.Scheduling;
using MedicalCenter.Domain.Appointments;
using MedicalCenter.Domain.Common;
using MedicalCenter.Domain.Locations;

using Microsoft.Extensions.Logging;

namespace MedicalCenter.Application.Appointments;

/// <summary>
/// Slot search, booking and cancellation for patients (BR-03, BR-04), and the location's appointments for its
/// administrator (BR-06). Every booking starts as <see cref="AppointmentStatus.PendingEligibility"/> holding the
/// slot, and the insurer is asked once the hold has committed (ADR-0004).
/// </summary>
public sealed partial class AppointmentService(
    IAppointmentRepository appointments,
    IScheduleRepository schedule,
    IEligibilityClient eligibility,
    ICurrentUser currentUser,
    TimeProvider time,
    BookingOptions options,
    ILogger<AppointmentService> logger)
{
    /// <summary>Widest date range one search or listing may cover: bounds the rows a request can touch.</summary>
    public const int MaxRangeDays = 31;

    public const int MaxPageSize = 100;

    /// <summary>How far back an administrator's listing goes.</summary>
    private const int MaxDaysBack = 366;

    private static readonly AppointmentStatus[] ScheduledStatuses =
        [AppointmentStatus.PendingEligibility, AppointmentStatus.Confirmed, AppointmentStatus.Completed];

    /// <summary>Free slots at any location (patients may book anywhere), filtered and paged.</summary>
    public async Task<PagedResult<AvailableSlotDto>> SearchSlotsAsync(SlotSearchCriteria criteria, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        EnsurePaging(criteria.Page, criteria.PageSize);
        var nowUtc = time.GetUtcNow();

        // Clinic-local "today" is at most a day behind UTC in our time zones; slots that already started are
        // dropped by the AfterUtc filter, so starting a day early only makes sure today is included everywhere.
        var earliest = DateOnly.FromDateTime(nowUtc.UtcDateTime).AddDays(-1);
        var (first, last) = ResolveRange(
            criteria.From,
            criteria.To,
            earliest,
            earliest,
            earliest.AddDays(7 * (ScheduleService.MaxWeeksAhead + 1)),
            defaultDays: 8); // yesterday (UTC) plus the next 7 days

        var rows = await appointments.SearchAvailableSlotsAsync(
            new SlotSearchQuery(
                criteria.LocationId,
                criteria.SpecialtyId,
                criteria.DoctorId,
                first,
                last,
                nowUtc,
                (criteria.Page - 1) * criteria.PageSize,
                criteria.PageSize + 1),
            cancellationToken).ConfigureAwait(false);

        return ToPage(rows, criteria.Page, criteria.PageSize, ToDto);
    }

    /// <summary>
    /// Holds the slot for the signed-in patient (ADR-0003 transaction; of two simultaneous bookings exactly one
    /// succeeds, the other gets a 409), then asks the insurer outside that transaction (ADR-0004). The returned
    /// status says how it ended: <c>Confirmed</c>, <c>Rejected</c> (slot released) or still <c>PendingEligibility</c>
    /// when the insurer couldn't answer, for the reconciliation worker to resolve.
    /// </summary>
    public async Task<AppointmentDto> BookAsync(Guid slotId, CancellationToken cancellationToken)
    {
        var patientId = RequirePatientId();
        var nowUtc = time.GetUtcNow();

        var appointment = await appointments.HoldSlotAsync(
            slotId,
            nowUtc,
            slot => Appointment.Hold(slot, patientId, nowUtc, options.HoldDuration),
            cancellationToken).ConfigureAwait(false);
        LogHeld(logger, appointment.Id, slotId, patientId, appointment.HoldExpiresAtUtc);

        var medicalId = await appointments.FindMedicalIdAsync(patientId, cancellationToken).ConfigureAwait(false);
        var outcome = string.IsNullOrWhiteSpace(medicalId)
            ? EligibilityOutcome.Unknown
            : await eligibility.CheckAsync(medicalId, cancellationToken).ConfigureAwait(false);

        // The appointment is still tracked from the hold. The worker leaves a new hold alone for one interval, so a
        // conflict here is rare; if the worker (or the patient's cancel) got there first, its state is the answer.
        EligibilityTransitions.Apply(appointment, outcome, time.GetUtcNow());
        if (await appointments.TrySaveTransitionAsync(appointment, cancellationToken).ConfigureAwait(false))
        {
            LogEligibilityResolved(logger, appointment.Id, outcome, appointment.Status);
        }
        else
        {
            LogEligibilityConflict(logger, appointment.Id, outcome);
        }

        return await GetMineAsync(appointment.Id, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>BR-04: the patient cancels their own appointment; the slot is free again in the same commit.</summary>
    public async Task<AppointmentDto> CancelAsync(Guid appointmentId, CancellationToken cancellationToken)
    {
        var patientId = RequirePatientId();
        var appointment = await appointments.FindAsync(appointmentId, cancellationToken).ConfigureAwait(false);

        // OI-06: the database lets a patient session read other patients' rows; this check is what refuses them.
        // Not found rather than forbidden, so an id doesn't reveal that someone else's appointment exists.
        if (appointment is null || appointment.PatientId != patientId)
        {
            throw new NotFoundException("Appointment");
        }

        var nowUtc = time.GetUtcNow();
        if (appointment.IsHoldExpired(nowUtc))
        {
            // The hold lapsed before the insurer answered: it resolves as Expired, which frees the slot just the
            // same. The eligibility worker would do this too; doing it here means the patient never waits for it.
            appointment.Expire(nowUtc);
        }
        else
        {
            appointment.Cancel(CancellationSource.Patient, nowUtc);
        }

        await appointments.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        LogReleasedByPatient(logger, appointment.Id, patientId, appointment.Status);

        return await GetMineAsync(appointment.Id, cancellationToken).ConfigureAwait(false);
    }

    public async Task<AppointmentDto> GetMineAsync(Guid appointmentId, CancellationToken cancellationToken)
    {
        var rows = await appointments.ListAsync(
            new AppointmentQuery { Id = appointmentId, PatientId = RequirePatientId(), Take = 1 },
            cancellationToken).ConfigureAwait(false);
        return rows.Count == 0 ? throw new NotFoundException("Appointment") : ToDto(rows[0]);
    }

    /// <summary>The signed-in patient's appointments, newest first. Never another patient's (BR-08, OI-06).</summary>
    public async Task<PagedResult<AppointmentDto>> ListMineAsync(int page, int pageSize, CancellationToken cancellationToken)
    {
        EnsurePaging(page, pageSize);
        var rows = await appointments.ListAsync(
            new AppointmentQuery
            {
                PatientId = RequirePatientId(),
                NewestFirst = true,
                Skip = (page - 1) * pageSize,
                Take = pageSize + 1,
            },
            cancellationToken).ConfigureAwait(false);
        return ToPage(rows, page, pageSize, ToDto);
    }

    /// <summary>The administrator's location's appointments, by clinic-local date (default: the next 7 days).</summary>
    public async Task<PagedResult<AppointmentDto>> ListForLocationAsync(
        LocationAppointmentsCriteria criteria,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        EnsurePaging(criteria.Page, criteria.PageSize);
        var location = await RequireLocationAsync(cancellationToken).ConfigureAwait(false);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(time.GetUtcNow(), location.TimeZoneInfo).DateTime);
        var (first, last) = ResolveRange(
            criteria.From,
            criteria.To,
            today,
            today.AddDays(-MaxDaysBack),
            today.AddDays(7 * (ScheduleService.MaxWeeksAhead + 1)),
            defaultDays: 7);

        var rows = await appointments.ListAsync(
            new AppointmentQuery
            {
                DoctorId = criteria.DoctorId,
                Statuses = criteria.Status is { } status ? [status] : null,
                FirstDate = first,
                LastDate = last,
                Skip = (criteria.Page - 1) * criteria.PageSize,
                Take = criteria.PageSize + 1,
            },
            cancellationToken).ConfigureAwait(false);
        return ToPage(rows, criteria.Page, criteria.PageSize, ToDto);
    }

    /// <summary>BR-06: only an administrator of the appointment's location completes it, once it has started.</summary>
    public async Task<AppointmentDto> CompleteAsync(Guid appointmentId, CancellationToken cancellationToken)
    {
        // The location filter hides other locations' appointments, so they are simply not found.
        var appointment = await appointments.FindAsync(appointmentId, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException("Appointment");

        appointment.Complete(time.GetUtcNow());
        await appointments.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        LogCompleted(logger, appointment.Id, currentUser.UserId);

        var rows = await appointments.ListAsync(new AppointmentQuery { Id = appointment.Id, Take = 1 }, cancellationToken)
            .ConfigureAwait(false);
        return ToDto(rows[0]);
    }

    /// <summary>The appointments that occupy (or occupied, if completed) slots in a doctor's clinic-local dates.</summary>
    internal Task<IReadOnlyList<AppointmentRow>> ListScheduledForDoctorAsync(
        Guid doctorId,
        DateOnly firstDate,
        DateOnly lastDate,
        CancellationToken cancellationToken) =>
        appointments.ListAsync(
            new AppointmentQuery
            {
                DoctorId = doctorId,
                Statuses = ScheduledStatuses,
                FirstDate = firstDate,
                LastDate = lastDate,
                Take = 7 * 24, // at most one per hour of the week
            },
            cancellationToken);

    private Guid RequirePatientId() =>
        currentUser.PatientId ?? throw new LocationScopeViolationException(typeof(Appointment), Guid.Empty);

    private async Task<Location> RequireLocationAsync(CancellationToken cancellationToken)
    {
        var locationId = currentUser.LocationId
            ?? throw new LocationScopeViolationException(typeof(Appointment), Guid.Empty);
        return await schedule.FindLocationAsync(locationId, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException("Location");
    }

    private static (DateOnly First, DateOnly Last) ResolveRange(
        DateOnly? from,
        DateOnly? to,
        DateOnly defaultFrom,
        DateOnly min,
        DateOnly max,
        int defaultDays)
    {
        var first = from ?? defaultFrom;
        if (first < min || first > max || (to is { } t && (t < min || t > max)))
        {
            throw new DomainException(
                "search.date_out_of_range",
                $"Dates must be between {min:yyyy-MM-dd} and {max:yyyy-MM-dd}.");
        }

        var last = to ?? first.AddDays(defaultDays - 1);
        if (last < first)
        {
            throw new DomainException("search.invalid_range", "The end date must not be before the start date.");
        }

        if (last.DayNumber - first.DayNumber >= MaxRangeDays)
        {
            throw new DomainException("search.range_too_wide", $"A date range can cover at most {MaxRangeDays} days.");
        }

        return (first, last);
    }

    private static void EnsurePaging(int page, int pageSize)
    {
        if (page < 1 || pageSize < 1 || pageSize > MaxPageSize)
        {
            throw new DomainException("paging.invalid", $"Page starts at 1 and a page holds 1 to {MaxPageSize} items.");
        }
    }

    // The repositories are asked for one row more than a page, which tells whether another page exists.
    private static PagedResult<TDto> ToPage<TRow, TDto>(IReadOnlyList<TRow> rows, int page, int pageSize, Func<TRow, TDto> map) =>
        new([.. rows.Take(pageSize).Select(map)], page, pageSize, rows.Count > pageSize);

    internal static DateTimeOffset ToLocal(DateTimeOffset utc, string timeZone) =>
        TimeZoneInfo.ConvertTime(utc, TimeZoneInfo.FindSystemTimeZoneById(timeZone));

    private static AvailableSlotDto ToDto(AvailableSlotRow row) => new(
        row.SlotId,
        row.LocationId,
        row.LocationName,
        row.TimeZone,
        row.DoctorId,
        $"{row.DoctorFirstName} {row.DoctorLastName}",
        row.SpecialtyId,
        row.SpecialtyName,
        row.StartsAtUtc,
        ToLocal(row.StartsAtUtc, row.TimeZone),
        ToLocal(row.EndsAtUtc, row.TimeZone));

    private static AppointmentDto ToDto(AppointmentRow row) => new(
        row.Id,
        row.Status,
        row.SlotId,
        row.LocationId,
        row.LocationName,
        row.TimeZone,
        row.DoctorId,
        $"{row.DoctorFirstName} {row.DoctorLastName}",
        row.SpecialtyName,
        row.PatientId,
        $"{row.PatientFirstName} {row.PatientLastName}",
        row.StartsAtUtc,
        ToLocal(row.StartsAtUtc, row.TimeZone),
        ToLocal(row.EndsAtUtc, row.TimeZone),
        row.HoldExpiresAtUtc,
        row.CancelledBy,
        row.StatusReason);

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Appointment {AppointmentId} holds slot {SlotId} for patient {PatientId} pending eligibility until {HoldExpiresAtUtc}")]
    private static partial void LogHeld(ILogger logger, Guid appointmentId, Guid slotId, Guid patientId, DateTimeOffset? holdExpiresAtUtc);

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Appointment {AppointmentId}: insurer outcome {Outcome} at booking, now {Status}")]
    private static partial void LogEligibilityResolved(ILogger logger, Guid appointmentId, EligibilityOutcome outcome, AppointmentStatus status);

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Appointment {AppointmentId}: insurer outcome {Outcome} at booking not applied, the appointment changed meanwhile")]
    private static partial void LogEligibilityConflict(ILogger logger, Guid appointmentId, EligibilityOutcome outcome);

    [LoggerMessage(Level = LogLevel.Information, Message = "Appointment {AppointmentId} released by patient {PatientId} as {Status}")]
    private static partial void LogReleasedByPatient(ILogger logger, Guid appointmentId, Guid patientId, AppointmentStatus status);

    [LoggerMessage(Level = LogLevel.Information, Message = "Appointment {AppointmentId} completed by administrator {UserId}")]
    private static partial void LogCompleted(ILogger logger, Guid appointmentId, Guid? userId);
}
