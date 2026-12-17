using MedicalCenter.Domain.Appointments;

namespace MedicalCenter.Application.Eligibility;

/// <summary>
/// Applies an insurer outcome to a pending appointment (ADR-0004). Shared by the booking request and the
/// reconciliation worker, so both resolve a hold the same way.
/// </summary>
public static class EligibilityTransitions
{
    public const string NotEligibleReason = "Insurance not eligible.";

    /// <summary>
    /// Eligible confirms, not eligible rejects (releasing the slot), and no answer records the attempt. A hold that
    /// lapsed while the insurer was being asked can no longer be confirmed: it expires instead, which also releases
    /// the slot. A definitive "not eligible" still rejects it, which tells the patient more than "expired".
    /// </summary>
    public static void Apply(Appointment appointment, EligibilityOutcome outcome, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(appointment);

        switch (outcome)
        {
            case EligibilityOutcome.NotEligible:
                appointment.Reject(NotEligibleReason, nowUtc);
                break;
            case EligibilityOutcome.Eligible when !appointment.IsHoldExpired(nowUtc):
                appointment.Confirm(nowUtc);
                break;
            case EligibilityOutcome.Unknown when !appointment.IsHoldExpired(nowUtc):
                appointment.RecordEligibilityAttempt(nowUtc);
                break;
            default:
                appointment.Expire(nowUtc);
                break;
        }
    }
}
