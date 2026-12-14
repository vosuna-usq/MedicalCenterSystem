using MedicalCenter.Domain.Common;

namespace MedicalCenter.Domain.Scheduling;

/// <summary>
/// A 1-hour block in one doctor's schedule (BR-02). Availability is not stored here: a slot is free when no
/// appointment in a slot-holding status references it (ADR-0003).
/// </summary>
public sealed class Slot : Entity, ILocationScoped
{
    public static readonly TimeSpan Duration = TimeSpan.FromHours(1);

    private Slot() { }

    public Slot(Guid locationId, Guid doctorId, DateTimeOffset startsAtUtc, DateOnly localDate)
    {
        if (startsAtUtc.Offset != TimeSpan.Zero)
        {
            throw new ArgumentException("Slot start must be in UTC.", nameof(startsAtUtc));
        }

        LocationId = locationId;
        DoctorId = doctorId;
        StartsAtUtc = startsAtUtc;
        EndsAtUtc = startsAtUtc + Duration;
        LocalDate = localDate;
        IsBookable = true;
    }

    public Guid LocationId { get; private set; }
    public Guid DoctorId { get; private set; }
    public DateTimeOffset StartsAtUtc { get; private set; }
    public DateTimeOffset EndsAtUtc { get; private set; }

    /// <summary>The clinic-local date of the slot, for day-off and weekly queries (ADR-0007).</summary>
    public DateOnly LocalDate { get; private set; }

    /// <summary>False once a day off covers the slot (BR-05).</summary>
    public bool IsBookable { get; private set; }

    public void EnsureCanBeBooked(DateTimeOffset nowUtc)
    {
        if (!IsBookable)
        {
            throw new DomainException("slot.not_bookable", "The doctor is not available at this time.");
        }

        if (StartsAtUtc <= nowUtc)
        {
            throw new DomainException("slot.in_past", "This slot has already started.");
        }
    }

    public void MarkUnbookable() => IsBookable = false;
}
