using MedicalCenter.Domain.Users;

namespace MedicalCenter.Application.Abstractions;

/// <summary>Identity for trusted internal work (migrations, seeding, the eligibility worker): sees every location.</summary>
public sealed class SystemCurrentUser : ICurrentUser
{
    public bool IsSystem => true;
    public Guid? UserId => null;
    public UserRole? Role => null;
    public Guid? LocationId => null;
    public Guid? DoctorId => null;
    public Guid? PatientId => null;
    public LocationScope LocationScope => LocationScope.All;
}
