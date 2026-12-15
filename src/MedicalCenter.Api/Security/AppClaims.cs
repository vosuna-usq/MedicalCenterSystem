namespace MedicalCenter.Api.Security;

/// <summary>
/// Claim names in our tokens. Inbound claim mapping is off, so these are read exactly as written
/// (<c>sub</c> and <c>role</c> are not renamed to the long WS-* URIs).
/// </summary>
internal static class AppClaims
{
    public const string Subject = "sub";
    public const string Role = "role";
    public const string LocationId = "location_id";
    public const string DoctorId = "doctor_id";
    public const string PatientId = "patient_id";
}
