namespace MedicalCenter.Domain.Users;

/// <summary>
/// A user's password hash, kept apart from <see cref="User"/> so the API's database role can never read it in bulk.
/// Login reads one hash for one e-mail through a dedicated database function (ADR-0005).
/// </summary>
public sealed class UserCredential
{
    private UserCredential() { }

    public UserCredential(Guid userId, string passwordHash)
    {
        UserId = userId;
        PasswordHash = passwordHash;
    }

    public Guid UserId { get; private set; }
    public string PasswordHash { get; private set; } = null!;
}
