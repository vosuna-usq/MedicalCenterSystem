using System.Security.Claims;

using MedicalCenter.Application.Abstractions;
using MedicalCenter.Domain.Users;

namespace MedicalCenter.Api.Security;

/// <summary>
/// Resolves the caller from the JWT claims (ADR-0005) and derives their location scope (ADR-0002).
/// Unauthenticated callers get <see cref="LocationScope.None"/>: no location-owned data is visible.
/// </summary>
internal sealed class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    public const string LocationIdClaim = "location_id";
    public const string DoctorIdClaim = "doctor_id";
    public const string PatientIdClaim = "patient_id";

    private ClaimsPrincipal? Principal => accessor.HttpContext?.User;

    public bool IsSystem => false;

    public Guid? UserId => ReadGuid(ClaimTypes.NameIdentifier);
    public UserRole? Role => Enum.TryParse<UserRole>(Principal?.FindFirstValue(ClaimTypes.Role), out var role) ? role : null;
    public Guid? LocationId => ReadGuid(LocationIdClaim);
    public Guid? DoctorId => ReadGuid(DoctorIdClaim);
    public Guid? PatientId => ReadGuid(PatientIdClaim);

    public LocationScope LocationScope => Role switch
    {
        UserRole.Patient => LocationScope.All,
        UserRole.Doctor or UserRole.Administrator when LocationId is { } id => LocationScope.For(id),
        _ => LocationScope.None,
    };

    private Guid? ReadGuid(string claimType) =>
        Guid.TryParse(Principal?.FindFirstValue(claimType), out var value) ? value : null;
}
