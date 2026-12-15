using MedicalCenter.Domain.Users;

using Microsoft.AspNetCore.Authorization;

namespace MedicalCenter.Api.Security;

/// <summary>
/// Role policies (ADR-0005). Every endpoint requires a signed-in user unless marked <c>[AllowAnonymous]</c>
/// (the fallback policy); these narrow it to one role. Resource rules and location scoping come on top.
/// </summary>
internal static class Policies
{
    public const string PatientOnly = nameof(PatientOnly);
    public const string DoctorOnly = nameof(DoctorOnly);
    public const string AdminOnly = nameof(AdminOnly);

    public static AuthorizationBuilder AddAppPolicies(this AuthorizationBuilder builder) => builder
        .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())
        .AddPolicy(PatientOnly, policy => RequireRole(policy, UserRole.Patient))
        .AddPolicy(DoctorOnly, policy => RequireRole(policy, UserRole.Doctor))
        .AddPolicy(AdminOnly, policy => RequireRole(policy, UserRole.Administrator));

    // Not the built-in RequireRole: it passes if ANY of several role claims matches, while scoping
    // (HttpCurrentUser) treats several role claims as no role. Both must read the role the same way.
    private static void RequireRole(AuthorizationPolicyBuilder policy, UserRole role) =>
        policy.RequireAuthenticatedUser().RequireAssertion(context => HttpCurrentUser.ReadRole(context.User) == role);
}
