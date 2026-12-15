namespace MedicalCenter.Application.Authentication;

/// <summary>
/// One row of <c>app_login_lookup</c>: the account behind an e-mail and its password hash.
/// A class, not a record, so the hash never shows up through a generated <c>ToString</c> in a log line.
/// </summary>
public sealed class LoginAccount(
    Guid userId,
    string passwordHash,
    string role,
    Guid? locationId,
    Guid? doctorId,
    Guid? patientId,
    bool isActive)
{
    public Guid UserId { get; } = userId;
    public string PasswordHash { get; } = passwordHash;

    /// <summary>The role as stored; parsed strictly by <see cref="LoginService"/>.</summary>
    public string Role { get; } = role;

    public Guid? LocationId { get; } = locationId;
    public Guid? DoctorId { get; } = doctorId;
    public Guid? PatientId { get; } = patientId;
    public bool IsActive { get; } = isActive;
}
