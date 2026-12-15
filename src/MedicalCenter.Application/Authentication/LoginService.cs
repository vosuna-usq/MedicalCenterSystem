using MedicalCenter.Domain.Users;

namespace MedicalCenter.Application.Authentication;

/// <summary>
/// Sign-in (ADR-0005). Every failure (unknown e-mail, wrong password, inactive account, malformed stored role)
/// returns null, so the caller can only answer with one generic error.
/// </summary>
public sealed class LoginService(ILoginLookup lookup, IPasswordVerifier verifier, ITokenIssuer tokenIssuer)
{
    public async Task<AccessToken?> LoginAsync(string email, string password, CancellationToken cancellationToken)
    {
        var account = await lookup.FindByEmailAsync(email, cancellationToken).ConfigureAwait(false);

        // Verify before any other check, so every path costs one hash computation.
        if (!verifier.Verify(account?.PasswordHash, password)
            || account is not { IsActive: true }
            || !UserRoleNames.TryParse(account.Role, out var role))
        {
            return null;
        }

        return tokenIssuer.Issue(new AuthenticatedUser(
            account.UserId, role, account.LocationId, account.DoctorId, account.PatientId));
    }
}
