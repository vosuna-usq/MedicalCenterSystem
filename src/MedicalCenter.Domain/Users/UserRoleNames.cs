namespace MedicalCenter.Domain.Users;

/// <summary>
/// Strict mapping between <see cref="UserRole"/> and its stored and claimed name. <c>Enum.TryParse</c> alone also
/// accepts numbers (<c>"3"</c>), comma lists (<c>"Patient, Doctor"</c>, combined into 3) and any casing; a role
/// coming from a token or the database must be exactly one defined name.
/// </summary>
public static class UserRoleNames
{
    public static bool TryParse(string? value, out UserRole role)
    {
        foreach (var candidate in Enum.GetValues<UserRole>())
        {
            if (string.Equals(value, candidate.ToString(), StringComparison.Ordinal))
            {
                role = candidate;
                return true;
            }
        }

        role = default;
        return false;
    }
}
