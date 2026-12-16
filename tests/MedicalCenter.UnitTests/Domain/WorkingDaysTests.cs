using MedicalCenter.Domain.Common;
using MedicalCenter.Domain.Doctors;

namespace MedicalCenter.UnitTests.Domain;

public class WorkingDaysTests
{
    private static Doctor CreateDoctor() =>
        new(Guid.CreateVersion7(), Guid.CreateVersion7(), "Ana", "Garcia", Shift.Morning, WorkingDays.MondayToFriday, false);

    [Fact]
    public void Days_of_week_round_trip_through_the_bit_mask()
    {
        var mask = WorkingDaysExtensions.FromDaysOfWeek([DayOfWeek.Friday, DayOfWeek.Monday, DayOfWeek.Monday]);

        Assert.Equal(WorkingDays.Monday | WorkingDays.Friday, mask);
        Assert.Equal([DayOfWeek.Monday, DayOfWeek.Friday], mask.ToDaysOfWeek());
    }

    [Fact]
    public void Sunday_is_not_a_working_day_BR01()
    {
        var ex = Assert.Throws<DomainException>(
            () => WorkingDaysExtensions.FromDaysOfWeek([DayOfWeek.Monday, DayOfWeek.Sunday]));
        Assert.Equal("doctor.invalid_working_day", ex.Code);
    }

    [Theory]
    [InlineData(0, "doctor.no_working_days")]
    [InlineData(1 << 6, "doctor.invalid_working_day")]
    public void A_schedule_needs_monday_to_saturday_days_only(int mask, string code)
    {
        var ex = Assert.Throws<DomainException>(() => CreateDoctor().ChangeSchedule(Shift.Morning, (WorkingDays)mask));
        Assert.Equal(code, ex.Code);
    }

    [Fact]
    public void An_unknown_shift_is_refused()
    {
        var ex = Assert.Throws<DomainException>(() => CreateDoctor().ChangeSchedule((Shift)7, WorkingDays.Monday));
        Assert.Equal("doctor.invalid_shift", ex.Code);
    }

    [Fact]
    public void Details_are_trimmed_and_names_are_required()
    {
        var doctor = CreateDoctor();
        doctor.UpdateDetails("  Luis ", " Perez", doctor.SpecialtyId, coversSundayEmergencies: true);

        Assert.Equal("Luis Perez", doctor.FullName);
        Assert.True(doctor.CoversSundayEmergencies);
        Assert.Equal("doctor.name_required",
            Assert.Throws<DomainException>(() => doctor.UpdateDetails(" ", "Perez", doctor.SpecialtyId, false)).Code);
    }
}
