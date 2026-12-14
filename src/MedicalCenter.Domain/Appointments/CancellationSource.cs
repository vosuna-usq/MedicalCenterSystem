namespace MedicalCenter.Domain.Appointments;

public enum CancellationSource
{
    /// <summary>The patient cancelled the booking.</summary>
    Patient = 1,

    /// <summary>The clinic cancelled it, e.g. because of a doctor's day off (BR-05).</summary>
    Clinic = 2,
}
