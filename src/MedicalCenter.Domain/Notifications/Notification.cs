using MedicalCenter.Domain.Appointments;
using MedicalCenter.Domain.Common;

namespace MedicalCenter.Domain.Notifications;

/// <summary>
/// A message owed to a patient, stored in the same transaction as the change it reports (an outbox row).
/// Delivery is out of scope: a future sender reads unsent rows and stamps <see cref="SentAtUtc"/>.
/// </summary>
public sealed class Notification : Entity, ILocationScoped
{
    private Notification() { }

    private Notification(Appointment appointment, NotificationKind kind, string message, DateTimeOffset nowUtc)
    {
        LocationId = appointment.LocationId;
        PatientId = appointment.PatientId;
        AppointmentId = appointment.Id;
        Kind = kind;
        Message = message;
        CreatedAtUtc = nowUtc;
    }

    public Guid LocationId { get; private set; }
    public Guid PatientId { get; private set; }
    public Guid AppointmentId { get; private set; }
    public NotificationKind Kind { get; private set; }
    public string Message { get; private set; } = null!;
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset? SentAtUtc { get; private set; }

    /// <summary>BR-05: the clinic cancelled the patient's appointment, and the patient must be told.</summary>
    public static Notification ClinicCancellation(Appointment appointment, string message, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(appointment);
        if (appointment.Status != AppointmentStatus.Cancelled || appointment.CancelledBy != CancellationSource.Clinic)
        {
            throw new InvalidOperationException("Only an appointment cancelled by the clinic gets this notification.");
        }

        return new Notification(appointment, NotificationKind.AppointmentCancelledByClinic, message, nowUtc);
    }
}

public enum NotificationKind
{
    AppointmentCancelledByClinic = 1,
}
