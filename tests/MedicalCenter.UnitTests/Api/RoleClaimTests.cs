using System.Security.Claims;

using MedicalCenter.Api.Security;
using MedicalCenter.Domain.Users;

namespace MedicalCenter.UnitTests.Api;

/// <summary>OI-02: only one claim with an exact role name counts as a role.</summary>
public sealed class RoleClaimTests
{
    [Theory]
    [InlineData("Patient", UserRole.Patient)]
    [InlineData("Doctor", UserRole.Doctor)]
    [InlineData("Administrator", UserRole.Administrator)]
    public void Exact_role_names_are_accepted(string claim, UserRole expected) =>
        Assert.Equal(expected, HttpCurrentUser.ReadRole(Principal(claim)));

    [Theory]
    [InlineData("3")]
    [InlineData("0")]
    [InlineData("Patient, Doctor")]
    [InlineData("patient")]
    [InlineData(" Patient")]
    [InlineData("")]
    public void Anything_else_is_no_role(string claim) =>
        Assert.Null(HttpCurrentUser.ReadRole(Principal(claim)));

    [Fact]
    public void Two_role_claims_are_no_role() =>
        Assert.Null(HttpCurrentUser.ReadRole(Principal("Patient", "Administrator")));

    [Fact]
    public void An_unauthenticated_identity_has_no_role()
    {
        var anonymous = new ClaimsPrincipal(new ClaimsIdentity([new Claim(AppClaims.Role, "Administrator")]));

        Assert.Null(HttpCurrentUser.ReadRole(anonymous));
    }

    private static ClaimsPrincipal Principal(params string[] roles) =>
        new(new ClaimsIdentity(roles.Select(r => new Claim(AppClaims.Role, r)), authenticationType: "Test"));
}
