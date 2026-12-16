using MedicalCenter.Application.Abstractions;
using MedicalCenter.Application.Common;
using MedicalCenter.Application.Doctors;
using MedicalCenter.Domain.Appointments;
using MedicalCenter.Domain.Common;
using MedicalCenter.Domain.Doctors;
using MedicalCenter.Domain.Locations;
using MedicalCenter.Domain.Notifications;
using MedicalCenter.Domain.Scheduling;

using Microsoft.Extensions.Logging;

namespace MedicalCenter.Application.Scheduling;

/// <summary>
/// Weekly slot generation, the week view and days off, for a location's administrator (BR-01, BR-02, BR-05).
/// Dates are clinic-local and "today" is today at the clinic, not on the server (ADR-0007).
/// </summary>
public sealed partial class ScheduleService(
    IDoctorRepository doctors,
    IScheduleRepository schedule,
    ICurrentUser currentUser,
    TimeProvider time,
    ILogger<ScheduleService> logger)
{
    /// <summary>How far ahead slots may be generated: bounds the work one request can cause.</summary>
    public const int MaxWeeksAhead = 12;

    /// <summary>How far back the week view goes (one year of history).</summary>
    public const int MaxWeeksBack = 52;

    /// <summary>Idempotent: generating the same week again creates only slots that are missing.</summary>
    public async Task<GenerateWeekResult> GenerateWeekAsync(DateOnly weekStart, CancellationToken cancellationToken)
    {
        var locationId = currentUser.LocationId
            ?? throw new LocationScopeViolationException(typeof(Slot), Guid.Empty);
        var location = await FindLocationAsync(locationId, cancellationToken).ConfigureAwait(false);
        var timeZone = location.TimeZoneInfo;
        var nowUtc = time.GetUtcNow();

        var currentWeek = WeeklySlotPlanner.WeekStartOf(LocalToday(timeZone, nowUtc));
        EnsureMonday(weekStart);
        if (weekStart < currentWeek)
        {
            throw new DomainException("schedule.week_in_past", "Slots cannot be generated for a past week.");
        }

        if (weekStart > currentWeek.AddDays(7 * MaxWeeksAhead))
        {
            throw new DomainException(
                "schedule.week_too_far",
                $"Slots can be generated up to {MaxWeeksAhead} weeks ahead.");
        }

        // In the current week, hours that already started are skipped: nobody can book them.
        var outcome = await schedule.GenerateSlotsAsync(
            locationId,
            activeDoctors => [.. activeDoctors
                .SelectMany(d => WeeklySlotPlanner.PlanWeek(d, weekStart, timeZone))
                .Where(s => s.StartsAtUtc > nowUtc)],
            cancellationToken).ConfigureAwait(false);
        LogWeekGenerated(logger, locationId, weekStart, outcome.SlotsPlanned, outcome.SlotsCreated);

        return new GenerateWeekResult(
            locationId,
            location.TimeZone,
            weekStart,
            weekStart.AddDays(6),
            outcome.Doctors,
            outcome.SlotsPlanned,
            outcome.SlotsCreated);
    }

    /// <summary>One doctor's week, grouped by clinic-local day; defaults to the current week.</summary>
    public async Task<WeekScheduleDto> GetWeekAsync(Guid doctorId, DateOnly? weekStart, CancellationToken cancellationToken)
    {
        var doctor = await FindDoctorAsync(doctorId, cancellationToken).ConfigureAwait(false);
        var location = await FindLocationAsync(doctor.LocationId, cancellationToken).ConfigureAwait(false);
        var timeZone = location.TimeZoneInfo;

        var currentWeek = WeeklySlotPlanner.WeekStartOf(LocalToday(timeZone, time.GetUtcNow()));
        var start = weekStart ?? currentWeek;
        EnsureMonday(start);

        // OI-13: a bounded window, so an absurd date is a 422 and not an overflow in AddDays.
        if (start < currentWeek.AddDays(-7 * MaxWeeksBack) || start > currentWeek.AddDays(7 * MaxWeeksAhead))
        {
            throw new DomainException(
                "schedule.week_out_of_range",
                $"A week can be viewed up to {MaxWeeksBack} weeks back and {MaxWeeksAhead} weeks ahead.");
        }

        var end = start.AddDays(6);

        var slots = await schedule.ListSlotsAsync(doctor.Id, start, end, cancellationToken).ConfigureAwait(false);
        var daysOff = (await schedule.ListDaysOffAsync(doctor.Id, start, end, cancellationToken).ConfigureAwait(false))
            .Select(d => d.Date)
            .ToHashSet();
        var slotsByDate = slots.ToLookup(s => s.LocalDate);

        var days = Enumerable.Range(0, 7)
            .Select(start.AddDays)
            .Select(date => new ScheduleDayDto(
                date,
                date.DayOfWeek,
                daysOff.Contains(date),
                [.. slotsByDate[date].OrderBy(s => s.StartsAtUtc).Select(s => ToDto(s, timeZone))]))
            .ToList();

        return new WeekScheduleDto(doctor.Id, location.TimeZone, start, end, days);
    }

    public async Task<IReadOnlyList<DayOffDto>> ListDaysOffAsync(Guid doctorId, CancellationToken cancellationToken)
    {
        var doctor = await FindDoctorAsync(doctorId, cancellationToken).ConfigureAwait(false);
        var daysOff = await schedule.ListDaysOffAsync(doctor.Id, DateOnly.MinValue, DateOnly.MaxValue, cancellationToken)
            .ConfigureAwait(false);
        return [.. daysOff.Select(ToDto)];
    }

    /// <summary>
    /// BR-05: the doctor's slots on that date stop being bookable, and appointments that still hold one of them
    /// are cancelled by the clinic. Each cancellation is logged so the clinic can trace what happened, and leaves a
    /// notification for the patient in the same transaction (OI-08).
    /// </summary>
    public async Task<DayOffResult> MarkDayOffAsync(Guid doctorId, DayOffInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var doctor = await FindDoctorAsync(doctorId, cancellationToken).ConfigureAwait(false);
        var location = await FindLocationAsync(doctor.LocationId, cancellationToken).ConfigureAwait(false);
        var nowUtc = time.GetUtcNow();

        if (input.Date < LocalToday(location.TimeZoneInfo, nowUtc))
        {
            throw new DomainException("day_off.in_past", "A day off cannot be recorded for a past date.");
        }

        var dayOff = new DayOff(doctor.LocationId, doctor.Id, input.Date, input.Reason, nowUtc);
        var reason = $"The doctor is not available on {input.Date:yyyy-MM-dd}.";

        var outcome = await schedule.RecordDayOffAsync(
            dayOff,
            nowUtc,
            appointment =>
            {
                // A hold that lapsed was never confirmed: it expires, and there is no booking to tell anyone about.
                if (appointment.IsHoldExpired(nowUtc))
                {
                    appointment.Expire(nowUtc);
                    return null;
                }

                appointment.Cancel(CancellationSource.Clinic, nowUtc, reason);
                return Notification.ClinicCancellation(
                    appointment,
                    $"Your appointment on {input.Date:yyyy-MM-dd} was cancelled by the clinic: {reason} Please book another time.",
                    nowUtc);
            },
            cancellationToken).ConfigureAwait(false);

        var cancelled = outcome.ResolvedAppointments.Where(a => a.Status == AppointmentStatus.Cancelled).ToList();
        foreach (var appointment in cancelled)
        {
            LogCancelledForDayOff(logger, appointment.Id, appointment.PatientId, doctor.Id, input.Date);
        }

        LogDayOffRecorded(logger, doctor.Id, input.Date, outcome.SlotsBlocked, cancelled.Count);

        return new DayOffResult(
            ToDto(dayOff),
            outcome.SlotsBlocked,
            [.. cancelled.Select(a => a.Id)]);
    }

    private static DateOnly LocalToday(TimeZoneInfo timeZone, DateTimeOffset nowUtc) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(nowUtc, timeZone).DateTime);

    private static void EnsureMonday(DateOnly weekStart)
    {
        if (weekStart.DayOfWeek != DayOfWeek.Monday)
        {
            throw new DomainException("schedule.week_start_not_monday", "A schedule week starts on a Monday.");
        }
    }

    private static SlotDto ToDto(Slot slot, TimeZoneInfo timeZone) => new(
        slot.Id,
        slot.StartsAtUtc,
        TimeZoneInfo.ConvertTime(slot.StartsAtUtc, timeZone),
        TimeZoneInfo.ConvertTime(slot.EndsAtUtc, timeZone),
        slot.IsBookable);

    private static DayOffDto ToDto(DayOff dayOff) =>
        new(dayOff.Id, dayOff.DoctorId, dayOff.Date, dayOff.Reason, dayOff.CreatedAtUtc);

    private async Task<Doctor> FindDoctorAsync(Guid doctorId, CancellationToken cancellationToken) =>
        await doctors.FindAsync(doctorId, cancellationToken).ConfigureAwait(false)
        ?? throw new NotFoundException("Doctor");

    private async Task<Location> FindLocationAsync(Guid locationId, CancellationToken cancellationToken) =>
        await schedule.FindLocationAsync(locationId, cancellationToken).ConfigureAwait(false)
        ?? throw new NotFoundException("Location");

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Generated week {WeekStart} for location {LocationId}: {SlotsPlanned} slots planned, {SlotsCreated} created")]
    private static partial void LogWeekGenerated(ILogger logger, Guid locationId, DateOnly weekStart, int slotsPlanned, int slotsCreated);

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Appointment {AppointmentId} of patient {PatientId} cancelled by the clinic: doctor {DoctorId} has a day off on {Date}")]
    private static partial void LogCancelledForDayOff(ILogger logger, Guid appointmentId, Guid patientId, Guid doctorId, DateOnly date);

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Day off {Date} recorded for doctor {DoctorId}: {SlotsBlocked} slots blocked, {Cancelled} appointments cancelled")]
    private static partial void LogDayOffRecorded(ILogger logger, Guid doctorId, DateOnly date, int slotsBlocked, int cancelled);
}
