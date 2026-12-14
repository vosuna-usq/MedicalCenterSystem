using MedicalCenter.Domain.Users;

namespace MedicalCenter.Application.Abstractions;

/// <summary>The authenticated caller, resolved once per request (or per background job).</summary>
public interface ICurrentUser
{
    /// <summary>True only for trusted internal work (migrator, seeding, background workers), never for a request.</summary>
    bool IsSystem { get; }

    Guid? UserId { get; }
    UserRole? Role { get; }
    Guid? LocationId { get; }
    Guid? DoctorId { get; }
    Guid? PatientId { get; }
    LocationScope LocationScope { get; }
}
