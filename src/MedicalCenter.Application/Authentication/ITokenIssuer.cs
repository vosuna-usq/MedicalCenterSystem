using MedicalCenter.Domain.Users;

namespace MedicalCenter.Application.Authentication;

/// <summary>Who signed in: everything the token carries, so scoping needs no database lookup per request.</summary>
public sealed record AuthenticatedUser(
    Guid UserId,
    UserRole Role,
    Guid? LocationId,
    Guid? DoctorId,
    Guid? PatientId);

public sealed record AccessToken(string Token, DateTimeOffset ExpiresAtUtc);

public interface ITokenIssuer
{
    AccessToken Issue(AuthenticatedUser user);
}
