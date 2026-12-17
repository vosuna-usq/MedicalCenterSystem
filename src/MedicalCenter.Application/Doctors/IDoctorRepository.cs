using MedicalCenter.Domain.Doctors;
using MedicalCenter.Domain.Locations;

namespace MedicalCenter.Application.Doctors;

/// <summary>Doctors and the specialty catalogue. Reads are limited to the caller's location scope (ADR-0002).</summary>
public interface IDoctorRepository
{
    Task<IReadOnlyList<Specialty>> ListSpecialtiesAsync(CancellationToken cancellationToken);
    Task<bool> SpecialtyExistsAsync(Guid specialtyId, CancellationToken cancellationToken);

    /// <summary>Every clinic location: patients book at any of them, so the list isn't location-scoped.</summary>
    Task<IReadOnlyList<Location>> ListLocationsAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<Doctor>> ListAsync(CancellationToken cancellationToken);
    Task<Doctor?> FindAsync(Guid doctorId, CancellationToken cancellationToken);

    /// <summary>
    /// Saves a change to the doctor's shift or working days unless the doctor has slots after
    /// <paramref name="afterUtc"/>; returns false, saving nothing, if they do. The check and the save hold the doctor
    /// row lock that slot generation waits for, so no generation can plan from the old schedule meanwhile.
    /// </summary>
    Task<bool> TrySaveScheduleChangeAsync(Doctor doctor, DateTimeOffset afterUtc, CancellationToken cancellationToken);

    void Add(Doctor doctor);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
