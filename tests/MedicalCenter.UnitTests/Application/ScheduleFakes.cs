using MedicalCenter.Application.Abstractions;
using MedicalCenter.Application.Doctors;
using MedicalCenter.Application.Scheduling;
using MedicalCenter.Domain.Appointments;
using MedicalCenter.Domain.Doctors;
using MedicalCenter.Domain.Locations;
using MedicalCenter.Domain.Notifications;
using MedicalCenter.Domain.Scheduling;
using MedicalCenter.Domain.Users;

namespace MedicalCenter.UnitTests.Application;

internal sealed class FixedTime(DateTimeOffset utcNow) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => utcNow;
}

internal sealed class FakeCurrentUser(Guid? locationId) : ICurrentUser
{
    public bool IsSystem => false;
    public Guid? UserId { get; } = Guid.CreateVersion7();
    public UserRole? Role => UserRole.Administrator;
    public Guid? LocationId => locationId;
    public Guid? DoctorId => null;
    public Guid? PatientId => null;
    public LocationScope LocationScope => locationId is { } id ? LocationScope.For(id) : LocationScope.None;
}

internal sealed class FakeDoctors : IDoctorRepository
{
    public List<Doctor> Doctors { get; } = [];
    public bool HasFutureSlots { get; set; }
    public int Saves { get; private set; }

    public Task<IReadOnlyList<Specialty>> ListSpecialtiesAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Specialty>>([]);

    public Task<bool> SpecialtyExistsAsync(Guid specialtyId, CancellationToken cancellationToken) =>
        Task.FromResult(specialtyId != Guid.Empty);

    public Task<IReadOnlyList<Location>> ListLocationsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Location>>([]);

    public Task<IReadOnlyList<Doctor>> ListAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Doctor>>(Doctors);

    public Task<Doctor?> FindAsync(Guid doctorId, CancellationToken cancellationToken) =>
        Task.FromResult(Doctors.Find(d => d.Id == doctorId));

    public Task<bool> TrySaveScheduleChangeAsync(Doctor doctor, DateTimeOffset afterUtc, CancellationToken cancellationToken)
    {
        if (HasFutureSlots)
        {
            return Task.FromResult(false);
        }

        Saves++;
        return Task.FromResult(true);
    }

    public void Add(Doctor doctor) => Doctors.Add(doctor);

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        Saves++;
        return Task.CompletedTask;
    }
}

internal sealed class FakeSchedule(Location location, FakeDoctors doctors) : IScheduleRepository
{
    public List<Slot> Slots { get; } = [];
    public List<DayOff> DaysOff { get; } = [];
    public List<Appointment> AppointmentsToCancel { get; } = [];
    public List<Notification> Notifications { get; } = [];

    public Task<Location?> FindLocationAsync(Guid locationId, CancellationToken cancellationToken) =>
        Task.FromResult(locationId == location.Id ? location : null);

    // Mimics ON CONFLICT (doctor_id, starts_at_utc) DO NOTHING.
    public Task<SlotGenerationOutcome> GenerateSlotsAsync(
        Guid locationId,
        Func<IReadOnlyList<Doctor>, IReadOnlyCollection<Slot>> plan,
        CancellationToken cancellationToken)
    {
        var active = doctors.Doctors.Where(d => d.LocationId == locationId && d.IsActive).ToList();
        var slots = plan(active);
        var created = 0;
        foreach (var slot in slots)
        {
            if (!Slots.Exists(s => s.DoctorId == slot.DoctorId && s.StartsAtUtc == slot.StartsAtUtc))
            {
                Slots.Add(slot);
                created++;
            }
        }

        return Task.FromResult(new SlotGenerationOutcome(active.Count, slots.Count, created));
    }

    public Task<IReadOnlyList<Slot>> ListSlotsAsync(Guid doctorId, DateOnly firstDate, DateOnly lastDate, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Slot>>(
            [.. Slots.Where(s => s.DoctorId == doctorId && s.LocalDate >= firstDate && s.LocalDate <= lastDate)]);

    public Task<IReadOnlyList<DayOff>> ListDaysOffAsync(Guid doctorId, DateOnly firstDate, DateOnly lastDate, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DayOff>>(
            [.. DaysOff.Where(d => d.DoctorId == doctorId && d.Date >= firstDate && d.Date <= lastDate)]);

    public Task<DayOffOutcome> RecordDayOffAsync(
        DayOff dayOff,
        DateTimeOffset nowUtc,
        Func<Appointment, Notification?> resolve,
        CancellationToken cancellationToken)
    {
        DaysOff.Add(dayOff);
        Notifications.AddRange(AppointmentsToCancel.Select(resolve).OfType<Notification>());
        return Task.FromResult(new DayOffOutcome(Slots.Count(s => s.LocalDate == dayOff.Date), AppointmentsToCancel));
    }
}
