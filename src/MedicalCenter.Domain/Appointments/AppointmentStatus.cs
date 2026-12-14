namespace MedicalCenter.Domain.Appointments;

/// <summary>
/// Appointment lifecycle (ADR-0004):
/// PendingEligibility → Confirmed | Rejected | Expired | Cancelled;
/// Confirmed → Cancelled | Completed.
/// Stored as text so the partial unique index predicate stays readable.
/// </summary>
public enum AppointmentStatus
{
    PendingEligibility = 1,
    Confirmed = 2,
    Cancelled = 3,
    Completed = 4,
    Rejected = 5,
    Expired = 6,
}

public static class AppointmentStatuses
{
    /// <summary>
    /// Statuses that occupy the slot. Must match the predicate of <c>ux_appointments_active_slot</c>
    /// (ADR-0003); a unit test keeps them in sync.
    /// </summary>
    public static readonly IReadOnlySet<AppointmentStatus> HoldingSlot =
        new HashSet<AppointmentStatus> { AppointmentStatus.PendingEligibility, AppointmentStatus.Confirmed };

    public static bool HoldsSlot(this AppointmentStatus status) => HoldingSlot.Contains(status);
}
