using System.Globalization;

using MedicalCenter.Application.Abstractions;
using MedicalCenter.Application.Common;
using MedicalCenter.Application.Scheduling;
using MedicalCenter.Domain.Appointments;
using MedicalCenter.Domain.Common;
using MedicalCenter.Domain.Doctors;
using MedicalCenter.Domain.Locations;
using MedicalCenter.Domain.Notifications;
using MedicalCenter.Domain.Scheduling;

using Microsoft.Extensions.Logging.Abstractions;

namespace MedicalCenter.UnitTests.Application;

public sealed class ScheduleServiceTests
{
    private static readonly Location Central = new(Guid.CreateVersion7(), "CEN", "Central", "Reforma 100", "America/Mexico_City");
    private static readonly DateOnly ThisWeek = new(2026, 12, 14);

    // Wednesday 2026-12-16 15:00 UTC is 09:00 at the clinic (UTC-6).
    private static readonly DateTimeOffset WednesdayNineLocal = new(2026, 12, 16, 15, 0, 0, TimeSpan.Zero);

    private readonly FakeDoctors doctors = new();
    private readonly FakeSchedule schedule;
    private readonly Doctor morningDoctor =
        new(Central.Id, Guid.CreateVersion7(), "Ana", "Garcia", Shift.Morning, WorkingDays.MondayToSaturday, false);

    public ScheduleServiceTests()
    {
        schedule = new FakeSchedule(Central, doctors);
        doctors.Doctors.Add(morningDoctor);
    }

    private ScheduleService Service(DateTimeOffset? now = null, Guid? callerLocation = null) => new(
        doctors,
        schedule,
        new FakeCurrentUser(callerLocation ?? Central.Id),
        new FixedTime(now ?? WednesdayNineLocal),
        NullLogger<ScheduleService>.Instance);

    [Fact]
    public async Task Generating_the_current_week_skips_hours_that_already_started()
    {
        var result = await Service().GenerateWeekAsync(ThisWeek, CancellationToken.None);

        // Wednesday 10:00, 11:00, 12:00 plus Thursday to Saturday (3 x 5). 09:00 starts right now, so it's skipped.
        Assert.Equal(3 + 15, result.SlotsCreated);
        Assert.All(schedule.Slots, s => Assert.True(s.StartsAtUtc > WednesdayNineLocal));
        Assert.Equal("America/Mexico_City", result.TimeZone);
        Assert.Equal(new DateOnly(2026, 12, 20), result.WeekEnd);
    }

    [Fact]
    public async Task Generating_a_week_twice_creates_nothing_the_second_time()
    {
        var service = Service();
        var first = await service.GenerateWeekAsync(ThisWeek.AddDays(7), CancellationToken.None);
        var second = await service.GenerateWeekAsync(ThisWeek.AddDays(7), CancellationToken.None);

        Assert.Equal(30, first.SlotsCreated);
        Assert.Equal(30, second.SlotsPlanned);
        Assert.Equal(0, second.SlotsCreated);
    }

    [Theory]
    [InlineData(-7, "schedule.week_in_past")]
    [InlineData(1, "schedule.week_start_not_monday")]
    [InlineData(7 * (ScheduleService.MaxWeeksAhead + 1), "schedule.week_too_far")]
    public async Task Out_of_range_weeks_are_refused(int daysFromThisWeek, string code)
    {
        var ex = await Assert.ThrowsAsync<DomainException>(
            () => Service().GenerateWeekAsync(ThisWeek.AddDays(daysFromThisWeek), CancellationToken.None));
        Assert.Equal(code, ex.Code);
    }

    [Fact]
    public async Task The_last_allowed_week_can_be_generated()
    {
        var result = await Service().GenerateWeekAsync(ThisWeek.AddDays(7 * ScheduleService.MaxWeeksAhead), CancellationToken.None);
        Assert.Equal(30, result.SlotsCreated);
    }

    [Fact]
    public async Task This_week_is_the_clinic_week_not_the_utc_week()
    {
        // Monday 2026-12-21 03:00 UTC is still Sunday 21:00 at the clinic, so last week is still "this week".
        var sundayNightLocal = new DateTimeOffset(2026, 12, 21, 3, 0, 0, TimeSpan.Zero);

        var result = await Service(now: sundayNightLocal).GenerateWeekAsync(ThisWeek, CancellationToken.None);

        Assert.Equal(0, result.SlotsCreated); // every hour of that week already started
    }

    [Fact]
    public async Task A_caller_without_a_location_cannot_generate()
    {
        var service = new ScheduleService(
            doctors, schedule, new FakeCurrentUser(null), new FixedTime(WednesdayNineLocal), NullLogger<ScheduleService>.Instance);

        await Assert.ThrowsAsync<LocationScopeViolationException>(
            () => service.GenerateWeekAsync(ThisWeek.AddDays(7), CancellationToken.None));
    }

    [Fact]
    public async Task Week_view_lists_seven_local_days_and_flags_the_day_off()
    {
        var service = Service();
        await service.GenerateWeekAsync(ThisWeek.AddDays(7), CancellationToken.None);
        schedule.DaysOff.Add(new DayOff(Central.Id, morningDoctor.Id, new DateOnly(2026, 12, 23), "Conference", WednesdayNineLocal));

        var week = await service.GetWeekAsync(morningDoctor.Id, ThisWeek.AddDays(7), CancellationToken.None);

        Assert.Equal(7, week.Days.Count);
        Assert.Equal(DayOfWeek.Monday, week.Days[0].DayOfWeek);
        Assert.Empty(week.Days[6].Slots); // Sunday
        Assert.True(week.Days[2].IsDayOff);
        var first = week.Days[0].Slots[0];
        Assert.Equal(8, first.LocalStart.Hour);
        Assert.Equal(TimeSpan.FromHours(-6), first.LocalStart.Offset);
        Assert.Equal(9, first.LocalEnd.Hour);
    }

    [Fact]
    public async Task Week_view_of_another_locations_doctor_is_not_found()
    {
        await Assert.ThrowsAsync<NotFoundException>(
            () => Service().GetWeekAsync(Guid.CreateVersion7(), null, CancellationToken.None));
    }

    [Theory]
    [InlineData("9999-12-27")] // a Monday; AddDays(6) would overflow (OI-13)
    [InlineData("0001-01-01")]
    public async Task Week_view_refuses_a_week_outside_the_window(string monday)
    {
        var ex = await Assert.ThrowsAsync<DomainException>(
            () => Service().GetWeekAsync(morningDoctor.Id, DateOnly.Parse(monday, CultureInfo.InvariantCulture), CancellationToken.None));
        Assert.Equal("schedule.week_out_of_range", ex.Code);
    }

    [Fact]
    public async Task Day_off_may_be_today_at_the_clinic_even_when_utc_is_already_tomorrow()
    {
        // 2026-12-16 03:00 UTC is 2026-12-15 21:00 at the clinic.
        var service = Service(now: new DateTimeOffset(2026, 12, 16, 3, 0, 0, TimeSpan.Zero));

        var result = await service.MarkDayOffAsync(morningDoctor.Id, new DayOffInput(new(2026, 12, 15), null), CancellationToken.None);
        Assert.Equal(new DateOnly(2026, 12, 15), result.DayOff.Date);

        var ex = await Assert.ThrowsAsync<DomainException>(
            () => service.MarkDayOffAsync(morningDoctor.Id, new DayOffInput(new(2026, 12, 14), null), CancellationToken.None));
        Assert.Equal("day_off.in_past", ex.Code);
    }

    [Fact]
    public async Task Day_off_cancels_affected_appointments_as_the_clinic_BR05()
    {
        var slot = new Slot(Central.Id, morningDoctor.Id, new DateTimeOffset(2026, 12, 18, 15, 0, 0, TimeSpan.Zero), Central.TimeZoneInfo);
        var appointment = Appointment.Hold(slot, Guid.CreateVersion7(), WednesdayNineLocal, TimeSpan.FromMinutes(10));
        appointment.Confirm(WednesdayNineLocal);
        schedule.AppointmentsToCancel.Add(appointment);

        var result = await Service().MarkDayOffAsync(
            morningDoctor.Id, new DayOffInput(new(2026, 12, 18), "  Conference  "), CancellationToken.None);

        Assert.Equal(AppointmentStatus.Cancelled, appointment.Status);
        Assert.Equal(CancellationSource.Clinic, appointment.CancelledBy);
        Assert.Equal([appointment.Id], result.CancelledAppointmentIds);
        Assert.Equal("Conference", result.DayOff.Reason);

        // OI-08: the patient is owed a notification, stored with the cancellation.
        var notification = Assert.Single(schedule.Notifications);
        Assert.Equal(appointment.PatientId, notification.PatientId);
        Assert.Equal(appointment.Id, notification.AppointmentId);
        Assert.Equal(NotificationKind.AppointmentCancelledByClinic, notification.Kind);
    }

    [Fact]
    public async Task Day_off_expires_a_lapsed_hold_without_notifying_or_reporting_it_as_cancelled()
    {
        var slot = new Slot(Central.Id, morningDoctor.Id, new DateTimeOffset(2026, 12, 18, 15, 0, 0, TimeSpan.Zero), Central.TimeZoneInfo);
        var lapsed = Appointment.Hold(slot, Guid.CreateVersion7(), WednesdayNineLocal.AddMinutes(-30), TimeSpan.FromMinutes(10));
        schedule.AppointmentsToCancel.Add(lapsed);

        var result = await Service().MarkDayOffAsync(morningDoctor.Id, new DayOffInput(new(2026, 12, 18), null), CancellationToken.None);

        Assert.Equal(AppointmentStatus.Expired, lapsed.Status);
        Assert.Empty(result.CancelledAppointmentIds);
        Assert.Empty(schedule.Notifications);
    }
}
