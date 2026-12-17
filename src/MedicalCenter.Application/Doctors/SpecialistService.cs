using MedicalCenter.Application.Abstractions;
using MedicalCenter.Application.Common;
using MedicalCenter.Domain.Common;
using MedicalCenter.Domain.Doctors;

namespace MedicalCenter.Application.Doctors;

/// <summary>
/// Specialist management for a location's administrator. The location always comes from the caller, never from
/// the request, so an administrator can only register doctors at their own location (ADR-0002).
/// </summary>
public sealed class SpecialistService(IDoctorRepository doctors, ICurrentUser currentUser, TimeProvider time)
{
    public async Task<IReadOnlyList<SpecialtyDto>> ListSpecialtiesAsync(CancellationToken cancellationToken) =>
        [.. (await doctors.ListSpecialtiesAsync(cancellationToken).ConfigureAwait(false)).Select(s => new SpecialtyDto(s.Id, s.Name))];

    public async Task<IReadOnlyList<LocationDto>> ListLocationsAsync(CancellationToken cancellationToken) =>
        [.. (await doctors.ListLocationsAsync(cancellationToken).ConfigureAwait(false))
            .Select(l => new LocationDto(l.Id, l.Code, l.Name, l.Address, l.TimeZone))];

    public async Task<IReadOnlyList<DoctorDto>> ListAsync(CancellationToken cancellationToken) =>
        [.. (await doctors.ListAsync(cancellationToken).ConfigureAwait(false)).Select(DoctorDto.From)];

    public async Task<DoctorDto> GetAsync(Guid doctorId, CancellationToken cancellationToken) =>
        DoctorDto.From(await FindAsync(doctorId, cancellationToken).ConfigureAwait(false));

    public async Task<DoctorDto> CreateAsync(DoctorInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var locationId = currentUser.LocationId
            ?? throw new LocationScopeViolationException(typeof(Doctor), Guid.Empty);

        await EnsureSpecialtyExistsAsync(input.SpecialtyId, cancellationToken).ConfigureAwait(false);

        var doctor = new Doctor(
            locationId,
            input.SpecialtyId,
            input.FirstName,
            input.LastName,
            input.Shift,
            WorkingDaysExtensions.FromDaysOfWeek(input.WorkingDays),
            input.CoversSundayEmergencies);

        doctors.Add(doctor);
        await doctors.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return DoctorDto.From(doctor);
    }

    public async Task<DoctorDto> UpdateAsync(Guid doctorId, DoctorInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var doctor = await FindAsync(doctorId, cancellationToken).ConfigureAwait(false);
        await EnsureSpecialtyExistsAsync(input.SpecialtyId, cancellationToken).ConfigureAwait(false);

        var workingDays = WorkingDaysExtensions.FromDaysOfWeek(input.WorkingDays);
        var scheduleChanged = doctor.Shift != input.Shift || doctor.WorkingDays != workingDays;

        doctor.UpdateDetails(input.FirstName, input.LastName, input.SpecialtyId, input.CoversSundayEmergencies);
        doctor.ChangeSchedule(input.Shift, workingDays);

        if (!scheduleChanged)
        {
            await doctors.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        // BR-01: generated slots outside the new schedule would stay bookable. Until rescheduling is built (OI-09),
        // a schedule change waits until the doctor's generated weeks have passed.
        else if (!await doctors.TrySaveScheduleChangeAsync(doctor, time.GetUtcNow(), cancellationToken).ConfigureAwait(false))
        {
            throw new ConflictException(
                "doctor.schedule_has_future_slots",
                "This doctor already has slots generated for upcoming weeks, so the shift and working days cannot change yet.");
        }

        return DoctorDto.From(doctor);
    }

    private async Task<Doctor> FindAsync(Guid doctorId, CancellationToken cancellationToken) =>
        await doctors.FindAsync(doctorId, cancellationToken).ConfigureAwait(false)
        ?? throw new NotFoundException("Doctor");

    private async Task EnsureSpecialtyExistsAsync(Guid specialtyId, CancellationToken cancellationToken)
    {
        if (!await doctors.SpecialtyExistsAsync(specialtyId, cancellationToken).ConfigureAwait(false))
        {
            throw new DomainException("doctor.unknown_specialty", "The specialty does not exist.");
        }
    }
}
