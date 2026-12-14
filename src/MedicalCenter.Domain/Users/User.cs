using MedicalCenter.Domain.Common;

namespace MedicalCenter.Domain.Users;

/// <summary>
/// A sign-in account (ADR-0005). Administrators and doctors are bound to one location; patients are not.
/// The database enforces the same shape with a check constraint. The password hash lives in
/// <see cref="UserCredential"/>, a table the API's database role cannot read.
/// </summary>
public sealed class User : Entity
{
    private User() { }

    private User(string email, UserRole role, Guid? locationId, Guid? doctorId, Guid? patientId)
    {
        Email = email.Trim().ToLowerInvariant();
        Role = role;
        LocationId = locationId;
        DoctorId = doctorId;
        PatientId = patientId;
        IsActive = true;
    }

    public static User ForPatient(string email, Guid patientId) =>
        new(email, UserRole.Patient, null, null, patientId);

    public static User ForDoctor(string email, Guid locationId, Guid doctorId) =>
        new(email, UserRole.Doctor, locationId, doctorId, null);

    public static User ForAdministrator(string email, Guid locationId) =>
        new(email, UserRole.Administrator, locationId, null, null);

    public string Email { get; private set; } = null!;
    public UserRole Role { get; private set; }
    public Guid? LocationId { get; private set; }
    public Guid? DoctorId { get; private set; }
    public Guid? PatientId { get; private set; }
    public bool IsActive { get; private set; }
}
