namespace MedicalCenter.Application.Authentication;

/// <summary>Reads one account by e-mail for sign-in (ADR-0005). The only path by which the API sees a password hash.</summary>
public interface ILoginLookup
{
    Task<LoginAccount?> FindByEmailAsync(string email, CancellationToken cancellationToken);
}
