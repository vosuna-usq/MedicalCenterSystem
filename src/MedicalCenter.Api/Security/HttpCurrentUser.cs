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
    private ClaimsPrincipal? Principal => accessor.HttpContext?.User;

    public bool IsSystem => false;

    public Guid? UserId => ReadGuid(AppClaims.Subject);
    public UserRole? Role => ReadRole(Principal);
    public Guid? LocationId => ReadGuid(AppClaims.LocationId);
    public Guid? DoctorId => ReadGuid(AppClaims.DoctorId);
    public Guid? PatientId => ReadGuid(AppClaims.PatientId);

    public LocationScope LocationScope => Role switch
    {
        UserRole.Patient => LocationScope.All,
        UserRole.Doctor or UserRole.Administrator when LocationId is { } id => LocationScope.For(id),
        _ => LocationScope.None,
    };

    /// <summary>
    /// Exactly one role claim with an exact role name (OI-02); anything else is no role, so no scope.
    /// Only authenticated principals count: an unauthenticated identity never carries a role.
    /// </summary>
    internal static UserRole? ReadRole(ClaimsPrincipal? principal)
    {
        if (principal?.Identity?.IsAuthenticated != true)
        {
            return null;
        }

        var roles = principal.FindAll(AppClaims.Role).Take(2).ToList();
        return roles.Count == 1 && UserRoleNames.TryParse(roles[0].Value, out var role) ? role : null;
    }

    private Guid? ReadGuid(string claimType) =>
        Principal?.Identity?.IsAuthenticated == true
        && Guid.TryParse(Principal.FindFirstValue(claimType), out var value) ? value : null;
}
