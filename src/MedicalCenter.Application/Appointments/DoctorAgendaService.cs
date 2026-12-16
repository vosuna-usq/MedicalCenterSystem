using MedicalCenter.Application.Abstractions;
using MedicalCenter.Application.Scheduling;
using MedicalCenter.Domain.Doctors;

namespace MedicalCenter.Application.Appointments;

/// <summary>
/// BR-08: a doctor sees only their own schedule. The doctor comes from the token, never from the request, so there
/// is no id to tamper with.
/// </summary>
public sealed class DoctorAgendaService(ScheduleService schedule, AppointmentService appointments, ICurrentUser currentUser)
{
    /// <summary>The doctor's week grouped by clinic-local day, each slot with the appointment that occupies it.</summary>
    public async Task<DoctorWeekDto> GetMyWeekAsync(DateOnly? weekStart, CancellationToken cancellationToken)
    {
        var doctorId = currentUser.DoctorId ?? throw new LocationScopeViolationException(typeof(Doctor), Guid.Empty);
        var week = await schedule.GetWeekAsync(doctorId, weekStart, cancellationToken).ConfigureAwait(false);
        var rows = await appointments.ListScheduledForDoctorAsync(doctorId, week.WeekStart, week.WeekEnd, cancellationToken)
            .ConfigureAwait(false);

        // One slot-holding appointment per slot (ADR-0003); a completed one keeps its slot in the history.
        var bySlot = rows.ToLookup(r => r.SlotId);

        return new DoctorWeekDto(
            week.DoctorId,
            week.TimeZone,
            week.WeekStart,
            week.WeekEnd,
            [.. week.Days.Select(day => new DoctorDayDto(
                day.Date,
                day.DayOfWeek,
                day.IsDayOff,
                [.. day.Slots.Select(slot => new DoctorSlotDto(
                    slot,
                    bySlot[slot.Id].Select(r => new DoctorAppointmentDto(r.Id, r.Status, $"{r.PatientFirstName} {r.PatientLastName}"))
                        .FirstOrDefault()))]))]);
    }
}
