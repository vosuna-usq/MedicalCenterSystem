using MedicalCenter.Domain.Common;
using MedicalCenter.Domain.Doctors;
using MedicalCenter.Domain.Scheduling;

using static MedicalCenter.UnitTests.Domain.TestData;

namespace MedicalCenter.UnitTests.Domain;

public class WeeklySlotPlannerTests
{
    private static readonly DateOnly WeekOfDec14 = new(2026, 12, 14);

    // Tijuana follows US daylight-saving rules: 2026-03-08 springs forward, 2026-11-01 falls back (both Sundays, 02:00).
    private static readonly DateOnly WeekBeforeSpringForward = new(2026, 3, 2);
    private static readonly DateOnly WeekAfterSpringForward = new(2026, 3, 9);
    private static readonly DateOnly WeekBeforeFallBack = new(2026, 10, 26);
    private static readonly DateOnly WeekAfterFallBack = new(2026, 11, 2);

    private static Doctor CreateDoctor(Shift shift, WorkingDays days = WorkingDays.MondayToSaturday) =>
        new(LocationId, Guid.CreateVersion7(), "Ana", "Garcia", shift, days, coversSundayEmergencies: true);

    private static Slot At(IEnumerable<Slot> slots, DateOnly localDate, int localHour, TimeZoneInfo timeZone) =>
        Assert.Single(slots, s => s.LocalDate == localDate
            && TimeZoneInfo.ConvertTime(s.StartsAtUtc, timeZone).Hour == localHour);

    [Fact]
    public void Morning_doctor_gets_five_one_hour_slots_per_working_day_BR01_BR02()
    {
        var slots = WeeklySlotPlanner.PlanWeek(CreateDoctor(Shift.Morning), WeekOfDec14, MexicoCity);

        Assert.Equal(6 * 5, slots.Count);
        Assert.All(slots, s => Assert.Equal(Slot.Duration, s.EndsAtUtc - s.StartsAtUtc));
        Assert.All(slots, s => Assert.Equal(TimeSpan.Zero, s.StartsAtUtc.Offset));
        Assert.Equal(new DateTimeOffset(2026, 12, 14, 14, 0, 0, TimeSpan.Zero), slots[0].StartsAtUtc); // 08:00 at UTC-6
    }

    [Fact]
    public void Slots_follow_the_working_days_and_never_fall_on_sunday_BR01()
    {
        var doctor = CreateDoctor(Shift.Afternoon, WorkingDays.Monday | WorkingDays.Wednesday | WorkingDays.Friday);

        var slots = WeeklySlotPlanner.PlanWeek(doctor, WeekOfDec14, MexicoCity);

        Assert.Equal(
            [DayOfWeek.Monday, DayOfWeek.Wednesday, DayOfWeek.Friday],
            slots.Select(s => s.LocalDate.DayOfWeek).Distinct());
        Assert.Equal(3 * 6, slots.Count);
    }

    [Fact]
    public void Last_afternoon_slot_crosses_midnight_utc_but_keeps_the_clinic_date_OI05()
    {
        var slots = WeeklySlotPlanner.PlanWeek(CreateDoctor(Shift.Afternoon), WeekOfDec14, MexicoCity);

        // 18:00 on Monday in Mexico City is 00:00 on Tuesday in UTC.
        var last = At(slots, WeekOfDec14, 18, MexicoCity);
        Assert.Equal(new DateTimeOffset(2026, 12, 15, 0, 0, 0, TimeSpan.Zero), last.StartsAtUtc);
        Assert.Equal(WeekOfDec14, last.LocalDate);
    }

    [Fact]
    public void Tijuana_slots_stay_at_8_local_across_spring_forward_ADR0007()
    {
        var doctor = CreateDoctor(Shift.Morning);

        var before = WeeklySlotPlanner.PlanWeek(doctor, WeekBeforeSpringForward, Tijuana);
        var after = WeeklySlotPlanner.PlanWeek(doctor, WeekAfterSpringForward, Tijuana);

        // Saturday before the change is PST (UTC-8); Monday after is PDT (UTC-7).
        Assert.Equal(new DateTimeOffset(2026, 3, 7, 16, 0, 0, TimeSpan.Zero), At(before, new(2026, 3, 7), 8, Tijuana).StartsAtUtc);
        Assert.Equal(new DateTimeOffset(2026, 3, 9, 15, 0, 0, TimeSpan.Zero), At(after, new(2026, 3, 9), 8, Tijuana).StartsAtUtc);
        Assert.Equal(30, before.Count);
        Assert.Equal(30, after.Count);
    }

    [Fact]
    public void Tijuana_slots_stay_at_8_local_across_fall_back_ADR0007()
    {
        var doctor = CreateDoctor(Shift.Morning);

        var before = WeeklySlotPlanner.PlanWeek(doctor, WeekBeforeFallBack, Tijuana);
        var after = WeeklySlotPlanner.PlanWeek(doctor, WeekAfterFallBack, Tijuana);

        Assert.Equal(new DateTimeOffset(2026, 10, 31, 15, 0, 0, TimeSpan.Zero), At(before, new(2026, 10, 31), 8, Tijuana).StartsAtUtc);
        Assert.Equal(new DateTimeOffset(2026, 11, 2, 16, 0, 0, TimeSpan.Zero), At(after, new(2026, 11, 2), 8, Tijuana).StartsAtUtc);
    }

    [Fact]
    public void Tijuana_afternoon_slot_crosses_midnight_utc_in_winter_OI05()
    {
        var slots = WeeklySlotPlanner.PlanWeek(CreateDoctor(Shift.Afternoon), WeekAfterFallBack, Tijuana);

        // 16:00 PST on Monday is 00:00 UTC on Tuesday.
        var slot = At(slots, WeekAfterFallBack, 16, Tijuana);
        Assert.Equal(new DateTimeOffset(2026, 11, 3, 0, 0, 0, TimeSpan.Zero), slot.StartsAtUtc);
        Assert.Equal(WeekAfterFallBack, slot.LocalDate);
    }

    [Fact]
    public void A_local_hour_skipped_by_daylight_saving_gets_no_slot_ADR0007()
    {
        // A made-up zone that springs forward at 10:00 on the first Monday of March (10:00 -> 11:00).
        var slots = WeeklySlotPlanner.PlanWeek(CreateDoctor(Shift.Morning), WeekBeforeSpringForward, DaytimeDstZone);

        var monday = slots.Where(s => s.LocalDate == WeekBeforeSpringForward)
            .Select(s => TimeZoneInfo.ConvertTime(s.StartsAtUtc, DaytimeDstZone).Hour);
        Assert.Equal([8, 9, 11, 12], monday);
    }

    [Fact]
    public void A_local_hour_repeated_by_daylight_saving_gets_one_slot_at_its_first_occurrence_ADR0007()
    {
        // The same zone falls back at 11:00 on the first Monday of November, so 10:00-11:00 happens twice.
        var slots = WeeklySlotPlanner.PlanWeek(CreateDoctor(Shift.Morning), WeekAfterFallBack, DaytimeDstZone);

        var monday = slots.Where(s => s.LocalDate == WeekAfterFallBack).ToList();
        Assert.Equal(5, monday.Count);
        Assert.Equal(new DateTimeOffset(2026, 11, 2, 15, 0, 0, TimeSpan.Zero), monday[2].StartsAtUtc); // 10:00 at UTC-5
        Assert.Equal(new DateTimeOffset(2026, 11, 2, 17, 0, 0, TimeSpan.Zero), monday[3].StartsAtUtc); // 11:00 at UTC-6
        Assert.Equal(monday.Count, monday.Select(s => s.StartsAtUtc).Distinct().Count());
    }

    [Fact]
    public void A_week_must_start_on_monday()
    {
        var ex = Assert.Throws<DomainException>(
            () => WeeklySlotPlanner.PlanWeek(CreateDoctor(Shift.Morning), WeekOfDec14.AddDays(1), MexicoCity));
        Assert.Equal("schedule.week_start_not_monday", ex.Code);
    }

    [Theory]
    [InlineData("2026-12-14", "2026-12-14")]
    [InlineData("2026-12-19", "2026-12-14")]
    [InlineData("2026-12-20", "2026-12-14")] // Sunday belongs to the week that started on Monday
    [InlineData("2026-12-21", "2026-12-21")]
    public void Week_start_is_the_monday_on_or_before_the_date(string date, string expected) =>
        Assert.Equal(DateOnly.Parse(expected, System.Globalization.CultureInfo.InvariantCulture),
            WeeklySlotPlanner.WeekStartOf(DateOnly.Parse(date, System.Globalization.CultureInfo.InvariantCulture)));

    private static readonly TimeZoneInfo DaytimeDstZone = TimeZoneInfo.CreateCustomTimeZone(
        "Test/Daytime_DST",
        TimeSpan.FromHours(-6),
        "Daytime DST test zone",
        "Test Standard Time",
        "Test Daylight Time",
        [
            TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(
                DateTime.MinValue.Date,
                DateTime.MaxValue.Date,
                TimeSpan.FromHours(1),
                TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new DateTime(1, 1, 1, 10, 0, 0), 3, 1, DayOfWeek.Monday),
                TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new DateTime(1, 1, 1, 11, 0, 0), 11, 1, DayOfWeek.Monday)),
        ]);
}
