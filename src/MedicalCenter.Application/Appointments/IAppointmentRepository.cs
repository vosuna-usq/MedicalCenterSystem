using MedicalCenter.Domain.Appointments;
using MedicalCenter.Domain.Scheduling;

namespace MedicalCenter.Application.Appointments;

/// <summary>Appointments and slot availability. Reads are limited to the caller's location scope (ADR-0002).</summary>
public interface IAppointmentRepository
{
    /// <summary>
    /// Future, bookable slots of active doctors with no slot-holding appointment (a pending hold that lapsed before
    /// <see cref="SlotSearchQuery.AfterUtc"/> doesn't count), ordered by start.
    /// Returns at most <see cref="SlotSearchQuery.Take"/> rows.
    /// </summary>
    Task<IReadOnlyList<AvailableSlotRow>> SearchAvailableSlotsAsync(SlotSearchQuery query, CancellationToken cancellationToken);

    /// <summary>
    /// ADR-0003 booking transaction: locks the slot row <c>FOR SHARE</c> (so a concurrent day off waits, or is
    /// seen), expires a pending hold on the slot that lapsed before <paramref name="nowUtc"/>, passes the slot to
    /// <paramref name="hold"/>, inserts the appointment and commits.
    /// Throws <see cref="Common.NotFoundException"/> for an unknown slot and <see cref="Common.ConflictException"/>
    /// when another appointment already holds it.
    /// </summary>
    Task<Appointment> HoldSlotAsync(Guid slotId, DateTimeOffset nowUtc, Func<Slot, Appointment> hold, CancellationToken cancellationToken);

    /// <summary>A tracked appointment, for a state change followed by <see cref="SaveChangesAsync"/>.</summary>
    Task<Appointment?> FindAsync(Guid appointmentId, CancellationToken cancellationToken);

    Task<IReadOnlyList<AppointmentRow>> ListAsync(AppointmentQuery query, CancellationToken cancellationToken);

    /// <summary>Throws <c>DbUpdateConcurrencyException</c> (409) if another writer changed the row meanwhile.</summary>
    Task SaveChangesAsync(CancellationToken cancellationToken);
}

/// <param name="FirstDate">First clinic-local date, inclusive.</param>
/// <param name="LastDate">Last clinic-local date, inclusive.</param>
/// <param name="AfterUtc">Only slots that start after this instant (now).</param>
public sealed record SlotSearchQuery(
    Guid? LocationId,
    Guid? SpecialtyId,
    Guid? DoctorId,
    DateOnly FirstDate,
    DateOnly LastDate,
    DateTimeOffset AfterUtc,
    int Skip,
    int Take);

public sealed record AvailableSlotRow(
    Guid SlotId,
    Guid LocationId,
    string LocationName,
    string TimeZone,
    Guid DoctorId,
    string DoctorFirstName,
    string DoctorLastName,
    Guid SpecialtyId,
    string SpecialtyName,
    DateTimeOffset StartsAtUtc,
    DateTimeOffset EndsAtUtc);

/// <summary>
/// Appointment filters; null means "any". <see cref="Id"/> selects one appointment. Dates are clinic-local and
/// inclusive. The caller must set <see cref="PatientId"/> for a patient (OI-06: RLS lets a patient session read
/// every patient's appointment rows, so this filter is what keeps them apart).
/// </summary>
public sealed record AppointmentQuery
{
    public Guid? Id { get; init; }
    public Guid? PatientId { get; init; }
    public Guid? DoctorId { get; init; }
    public IReadOnlyCollection<AppointmentStatus>? Statuses { get; init; }
    public DateOnly? FirstDate { get; init; }
    public DateOnly? LastDate { get; init; }
    public bool NewestFirst { get; init; }
    public int Skip { get; init; }
    public int Take { get; init; } = 50;
}

public sealed record AppointmentRow(
    Guid Id,
    AppointmentStatus Status,
    Guid SlotId,
    Guid LocationId,
    string LocationName,
    string TimeZone,
    Guid DoctorId,
    string DoctorFirstName,
    string DoctorLastName,
    string SpecialtyName,
    Guid PatientId,
    string PatientFirstName,
    string PatientLastName,
    DateTimeOffset StartsAtUtc,
    DateTimeOffset EndsAtUtc,
    DateTimeOffset? HoldExpiresAtUtc,
    CancellationSource? CancelledBy,
    string? StatusReason);
