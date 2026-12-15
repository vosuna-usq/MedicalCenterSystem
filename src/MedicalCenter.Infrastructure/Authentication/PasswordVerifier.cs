using MedicalCenter.Application.Authentication;
using MedicalCenter.Domain.Users;

using Microsoft.AspNetCore.Identity;

namespace MedicalCenter.Infrastructure.Authentication;

/// <summary>Identity's PBKDF2 hasher (ADR-0005), the same one the seeder used. No hand-written crypto.</summary>
internal sealed class PasswordVerifier : IPasswordVerifier
{
    private static readonly PasswordHasher<User> Hasher = new();

    // A real hash of a random value: verifying against it costs the same as verifying a real account.
    private static readonly string DummyHash = Hasher.HashPassword(null!, Guid.NewGuid().ToString());

    public bool Verify(string? passwordHash, string password)
    {
        if (passwordHash is null)
        {
            VerifyAgainst(DummyHash, password);
            return false;
        }

        // SuccessRehashNeeded is still a match; rehashing would need a write grant on user_credentials, which
        // app_user deliberately doesn't have.
        return VerifyAgainst(passwordHash, password) != PasswordVerificationResult.Failed;
    }

    private static PasswordVerificationResult VerifyAgainst(string hash, string password)
    {
        try
        {
            // The hasher ignores the user argument (it only exists for custom hashers).
            return Hasher.VerifyHashedPassword(null!, hash, password);
        }
        catch (FormatException)
        {
            // A corrupt stored hash must look like any other failure (401, same timing), not a 500.
            Hasher.VerifyHashedPassword(null!, DummyHash, password);
            return PasswordVerificationResult.Failed;
        }
    }
}
