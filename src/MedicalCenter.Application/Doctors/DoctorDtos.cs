using MedicalCenter.Domain.Doctors;

namespace MedicalCenter.Application.Doctors;

public sealed record SpecialtyDto(Guid Id, string Name);

/// <summary>A clinic location with its IANA time zone, in which the clients show its times (ADR-0007).</summary>
public sealed record LocationDto(Guid Id, string Code, string Name, string Address, string TimeZone);

/// <summary>What an administrator sends to register or edit a specialist.</summary>
public sealed record DoctorInput(
    string FirstName,
    string LastName,
    Guid SpecialtyId,
    Shift Shift,
    IReadOnlyCollection<DayOfWeek> WorkingDays,
    bool CoversSundayEmergencies);

public sealed record DoctorDto(
    Guid Id,
    Guid LocationId,
    string FirstName,
    string LastName,
    Guid SpecialtyId,
    Shift Shift,
    IReadOnlyList<DayOfWeek> WorkingDays,
    bool CoversSundayEmergencies,
    bool IsActive)
{
    public static DoctorDto From(Doctor doctor)
    {
        ArgumentNullException.ThrowIfNull(doctor);
        return new DoctorDto(
            doctor.Id,
            doctor.LocationId,
            doctor.FirstName,
            doctor.LastName,
            doctor.SpecialtyId,
            doctor.Shift,
            doctor.WorkingDays.ToDaysOfWeek(),
            doctor.CoversSundayEmergencies,
            doctor.IsActive);
    }
}
