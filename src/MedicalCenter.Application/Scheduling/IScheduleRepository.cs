using MedicalCenter.Domain.Appointments;
using MedicalCenter.Domain.Doctors;
using MedicalCenter.Domain.Locations;
using MedicalCenter.Domain.Scheduling;

namespace MedicalCenter.Application.Scheduling;

/// <summary>Slots and days off. Reads and writes are limited to the caller's location scope (ADR-0002).</summary>
public interface IScheduleRepository
{
    Task<Location?> FindLocationAsync(Guid locationId, CancellationToken cancellationToken);

    /// <summary>
    /// Locks the location's active doctors, passes them to <paramref name="plan"/>, and inserts the planned slots
    /// that don't exist yet (same doctor and start), so running a week twice creates nothing the second time
    /// (ADR-0007). The doctors are read under the lock, so a concurrent schedule change or day off is either fully
    /// before or fully after the generation (ADR-0003). A slot on a recorded day off is stored unbookable.
    /// </summary>
    Task<SlotGenerationOutcome> GenerateSlotsAsync(
        Guid locationId,
        Func<IReadOnlyList<Doctor>, IReadOnlyCollection<Slot>> plan,
        CancellationToken cancellationToken);

    /// <summary>A doctor's slots whose clinic-local date is in [<paramref name="firstDate"/>, <paramref name="lastDate"/>].</summary>
    Task<IReadOnlyList<Slot>> ListSlotsAsync(Guid doctorId, DateOnly firstDate, DateOnly lastDate, CancellationToken cancellationToken);

    Task<IReadOnlyList<DayOff>> ListDaysOffAsync(Guid doctorId, DateOnly firstDate, DateOnly lastDate, CancellationToken cancellationToken);

    /// <summary>
    /// BR-05 in one transaction (ADR-0003): records the day off, makes the doctor's slots on that date unbookable,
    /// then passes every appointment that still holds one of those slots and has not started to
    /// <paramref name="cancel"/>. Throws <see cref="Common.ConflictException"/> if the day off already exists.
    /// </summary>
    Task<DayOffOutcome> RecordDayOffAsync(
        DayOff dayOff,
        DateTimeOffset nowUtc,
        Action<Appointment> cancel,
        CancellationToken cancellationToken);
}

public sealed record SlotGenerationOutcome(int Doctors, int SlotsPlanned, int SlotsCreated);

public sealed record DayOffOutcome(int SlotsBlocked, IReadOnlyList<Appointment> CancelledAppointments);
