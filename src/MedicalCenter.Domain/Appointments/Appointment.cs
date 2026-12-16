using MedicalCenter.Domain.Common;
using MedicalCenter.Domain.Scheduling;

namespace MedicalCenter.Domain.Appointments;

/// <summary>
/// A patient's booking of a slot. Every booking starts as <see cref="AppointmentStatus.PendingEligibility"/>
/// holding the slot, and is resolved by the insurer's answer or by the hold expiring (ADR-0004).
/// </summary>
public sealed class Appointment : Entity, ILocationScoped
{
    private Appointment() { }

    private Appointment(Slot slot, Guid patientId, DateTimeOffset nowUtc, DateTimeOffset holdExpiresAtUtc)
    {
        LocationId = slot.LocationId;
        SlotId = slot.Id;
        DoctorId = slot.DoctorId;
        PatientId = patientId;
        StartsAtUtc = slot.StartsAtUtc;
        Status = AppointmentStatus.PendingEligibility;
        CreatedAtUtc = nowUtc;
        HoldExpiresAtUtc = holdExpiresAtUtc;
    }

    public Guid LocationId { get; private set; }
    public Guid SlotId { get; private set; }

    /// <summary>Copied from the slot so doctor and patient views don't need a join.</summary>
    public Guid DoctorId { get; private set; }

    public Guid PatientId { get; private set; }

    /// <summary>Copied from the slot (immutable once generated) for sorting and weekly views.</summary>
    public DateTimeOffset StartsAtUtc { get; private set; }

    public AppointmentStatus Status { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }

    /// <summary>Set while pending: after this instant the hold is released (never later than the slot start).</summary>
    public DateTimeOffset? HoldExpiresAtUtc { get; private set; }

    public DateTimeOffset? ConfirmedAtUtc { get; private set; }
    public DateTimeOffset? CancelledAtUtc { get; private set; }
    public CancellationSource? CancelledBy { get; private set; }
    public DateTimeOffset? CompletedAtUtc { get; private set; }

    /// <summary>Why the appointment ended in Rejected, Expired or a clinic cancellation.</summary>
    public string? StatusReason { get; private set; }

    public int EligibilityAttempts { get; private set; }
    public DateTimeOffset? LastEligibilityAttemptAtUtc { get; private set; }

    /// <summary>Optimistic concurrency token (Postgres <c>xmin</c>): the worker and a patient can't both win a transition.</summary>
    public uint Version { get; private set; }

    /// <summary>Creates a booking that holds the slot while insurance eligibility is checked.</summary>
    public static Appointment Hold(Slot slot, Guid patientId, DateTimeOffset nowUtc, TimeSpan holdDuration)
    {
        ArgumentNullException.ThrowIfNull(slot);
        // OI-03: a zero or negative hold would expire the booking on creation and the worker would release it.
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(holdDuration, TimeSpan.Zero);
        slot.EnsureCanBeBooked(nowUtc);

        var expires = nowUtc + holdDuration;
        if (expires > slot.StartsAtUtc)
        {
            expires = slot.StartsAtUtc;
        }

        return new Appointment(slot, patientId, nowUtc, expires);
    }

    /// <summary>
    /// An insurer call that gave no definitive answer. A call that did answer is counted by <see cref="Confirm"/> or
    /// <see cref="Reject"/> instead, so each call counts once.
    /// </summary>
    public void RecordEligibilityAttempt(DateTimeOffset nowUtc)
    {
        EnsureStatus(AppointmentStatus.PendingEligibility, "record an eligibility attempt for");
        EligibilityAttempts++;
        LastEligibilityAttemptAtUtc = nowUtc;
    }

    public bool IsHoldExpired(DateTimeOffset nowUtc) =>
        Status == AppointmentStatus.PendingEligibility && HoldExpiresAtUtc <= nowUtc;

    /// <summary>The insurer confirmed eligibility.</summary>
    public void Confirm(DateTimeOffset nowUtc)
    {
        EnsureStatus(AppointmentStatus.PendingEligibility, "confirm");
        if (IsHoldExpired(nowUtc))
        {
            throw new DomainException("appointment.hold_expired", "The reservation expired before it could be confirmed.");
        }

        EligibilityAttempts++; // the call that answered "eligible" is an attempt, as for Reject
        LastEligibilityAttemptAtUtc = nowUtc;
        Status = AppointmentStatus.Confirmed;
        ConfirmedAtUtc = nowUtc;
        HoldExpiresAtUtc = null;
    }

    /// <summary>The insurer answered "not eligible". Releases the slot.</summary>
    public void Reject(string reason, DateTimeOffset nowUtc)
    {
        EnsureStatus(AppointmentStatus.PendingEligibility, "reject");
        EligibilityAttempts++; // OI-04: a "not eligible" answer is an attempt too.
        Status = AppointmentStatus.Rejected;
        StatusReason = reason;
        HoldExpiresAtUtc = null;
        LastEligibilityAttemptAtUtc = nowUtc;
    }

    /// <summary>The insurer never answered within the hold window. Releases the slot.</summary>
    public void Expire(DateTimeOffset nowUtc)
    {
        EnsureStatus(AppointmentStatus.PendingEligibility, "expire");
        if (!IsHoldExpired(nowUtc))
        {
            throw new DomainException("appointment.hold_active", "The reservation has not expired yet.");
        }

        Status = AppointmentStatus.Expired;
        StatusReason = "Insurance eligibility could not be verified in time.";
        HoldExpiresAtUtc = null;
    }

    /// <summary>
    /// BR-04: cancelling releases the slot at once (it leaves the partial unique index).
    /// Only future appointments can be cancelled: a visit that already started must be completed, so it stays in
    /// the history. A pending hold that already expired is not cancellable either; it is resolved as Expired.
    /// </summary>
    public void Cancel(CancellationSource by, DateTimeOffset nowUtc, string? reason = null)
    {
        if (!Status.HoldsSlot())
        {
            throw new DomainException(
                "appointment.invalid_transition",
                $"An appointment in status {Status} cannot be cancelled.");
        }

        if (nowUtc >= StartsAtUtc)
        {
            throw new DomainException("appointment.already_started", "An appointment that has started cannot be cancelled.");
        }

        if (IsHoldExpired(nowUtc))
        {
            throw new DomainException("appointment.hold_expired", "The reservation already expired and its slot was released.");
        }

        Status = AppointmentStatus.Cancelled;
        CancelledBy = by;
        CancelledAtUtc = nowUtc;
        StatusReason = reason;
        HoldExpiresAtUtc = null;
    }

    /// <summary>BR-06: only administrators complete appointments; authorization is checked by the caller.</summary>
    public void Complete(DateTimeOffset nowUtc)
    {
        EnsureStatus(AppointmentStatus.Confirmed, "complete");
        if (nowUtc < StartsAtUtc)
        {
            throw new DomainException("appointment.not_started", "An appointment cannot be completed before it starts.");
        }

        Status = AppointmentStatus.Completed;
        CompletedAtUtc = nowUtc;
    }

    private void EnsureStatus(AppointmentStatus expected, string action)
    {
        if (Status != expected)
        {
            throw new DomainException(
                "appointment.invalid_transition",
                $"Cannot {action} an appointment in status {Status}.");
        }
    }
}
