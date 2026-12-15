namespace MedicalCenter.Application.Authentication;

public interface IPasswordVerifier
{
    /// <summary>
    /// True when <paramref name="password"/> matches <paramref name="passwordHash"/>. With no hash (unknown e-mail)
    /// it still does the same hashing work and returns false, so response time doesn't reveal which e-mails exist.
    /// </summary>
    bool Verify(string? passwordHash, string password);
}
