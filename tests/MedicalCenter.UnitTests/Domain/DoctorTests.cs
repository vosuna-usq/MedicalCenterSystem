using MedicalCenter.Domain.Common;
using MedicalCenter.Domain.Doctors;

namespace MedicalCenter.UnitTests.Domain;

public class DoctorTests
{
    private static readonly DateOnly Monday = new(2026, 12, 14);
    private static readonly DateOnly Sunday = new(2026, 12, 20);

    private static Doctor Create(Shift shift, WorkingDays days) =>
        new(Guid.CreateVersion7(), Guid.CreateVersion7(), "Ana", "Garcia", shift, days, coversSundayEmergencies: false);

    [Theory]
    [InlineData(8, true)]
    [InlineData(12, true)]
    [InlineData(13, false)]
    [InlineData(7, false)]
    [InlineData(23, false)] // TimeOnly wraps at midnight: 23:00 + 1h = 00:00 must not count as inside the shift
    [InlineData(0, false)]
    public void Morning_shift_slots_run_from_8_to_13_BR01(int hour, bool expected) =>
        Assert.Equal(expected, Create(Shift.Morning, WorkingDays.MondayToSaturday).WorksAt(Monday, new TimeOnly(hour, 0)));

    [Theory]
    [InlineData(13, true)]
    [InlineData(18, true)]
    [InlineData(19, false)]
    [InlineData(12, false)]
    [InlineData(23, false)]
    public void Afternoon_shift_slots_run_from_13_to_19_BR01(int hour, bool expected) =>
        Assert.Equal(expected, Create(Shift.Afternoon, WorkingDays.MondayToSaturday).WorksAt(Monday, new TimeOnly(hour, 0)));

    [Fact]
    public void No_slots_outside_working_days_or_on_sunday_BR01()
    {
        var doctor = Create(Shift.Morning, WorkingDays.Tuesday | WorkingDays.Thursday);

        Assert.False(doctor.WorksAt(Monday, new TimeOnly(9, 0)));
        Assert.True(doctor.WorksAt(Monday.AddDays(1), new TimeOnly(9, 0)));
        Assert.False(Create(Shift.Morning, WorkingDays.MondayToSaturday).WorksAt(Sunday, new TimeOnly(9, 0)));
    }

    [Fact]
    public void A_doctor_must_work_at_least_one_day()
    {
        var ex = Assert.Throws<DomainException>(() => Create(Shift.Morning, WorkingDays.None));
        Assert.Equal("doctor.no_working_days", ex.Code);
    }
}
