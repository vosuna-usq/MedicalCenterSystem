using MedicalCenter.Application.Abstractions;
using MedicalCenter.Application.Common;
using MedicalCenter.Application.Doctors;
using MedicalCenter.Domain.Common;
using MedicalCenter.Domain.Doctors;

namespace MedicalCenter.UnitTests.Application;

public sealed class SpecialistServiceTests
{
    private static readonly Guid LocationId = Guid.CreateVersion7();
    private static readonly Guid Cardiology = Guid.CreateVersion7();

    private readonly FakeDoctors doctors = new();

    private SpecialistService Service(Guid? callerLocation) =>
        new(doctors, new FakeCurrentUser(callerLocation), new FixedTime(new DateTimeOffset(2026, 12, 16, 15, 0, 0, TimeSpan.Zero)));

    private static DoctorInput Input(Shift shift = Shift.Morning, DayOfWeek[]? days = null, string firstName = "Ana") =>
        new(firstName, "Garcia", Cardiology, shift, days ?? [DayOfWeek.Monday, DayOfWeek.Tuesday], CoversSundayEmergencies: false);

    [Fact]
    public async Task A_new_doctor_belongs_to_the_administrators_location()
    {
        var created = await Service(LocationId).CreateAsync(Input(), CancellationToken.None);

        Assert.Equal(LocationId, created.LocationId);
        Assert.Equal([DayOfWeek.Monday, DayOfWeek.Tuesday], created.WorkingDays);
        Assert.Equal(1, doctors.Saves);
    }

    [Fact]
    public async Task A_caller_without_a_location_cannot_register_doctors() =>
        await Assert.ThrowsAsync<LocationScopeViolationException>(() => Service(null).CreateAsync(Input(), CancellationToken.None));

    [Fact]
    public async Task An_unknown_specialty_is_refused()
    {
        var ex = await Assert.ThrowsAsync<DomainException>(
            () => Service(LocationId).CreateAsync(Input() with { SpecialtyId = Guid.Empty }, CancellationToken.None));
        Assert.Equal("doctor.unknown_specialty", ex.Code);
    }

    [Fact]
    public async Task Schedule_cannot_change_while_future_slots_exist_BR01()
    {
        var service = Service(LocationId);
        var doctor = await service.CreateAsync(Input(), CancellationToken.None);
        doctors.HasFutureSlots = true;

        var ex = await Assert.ThrowsAsync<ConflictException>(
            () => service.UpdateAsync(doctor.Id, Input(shift: Shift.Afternoon), CancellationToken.None));
        Assert.Equal("doctor.schedule_has_future_slots", ex.Code);
        Assert.Equal(1, doctors.Saves); // only the create was saved
    }

    [Fact]
    public async Task Details_can_change_while_future_slots_exist()
    {
        var service = Service(LocationId);
        var doctor = await service.CreateAsync(Input(), CancellationToken.None);
        doctors.HasFutureSlots = true;

        var updated = await service.UpdateAsync(doctor.Id, Input(firstName: "Ana Maria"), CancellationToken.None);

        Assert.Equal("Ana Maria", updated.FirstName);
    }

    [Fact]
    public async Task Updating_an_unknown_doctor_is_not_found() =>
        await Assert.ThrowsAsync<NotFoundException>(
            () => Service(LocationId).UpdateAsync(Guid.CreateVersion7(), Input(), CancellationToken.None));
}
