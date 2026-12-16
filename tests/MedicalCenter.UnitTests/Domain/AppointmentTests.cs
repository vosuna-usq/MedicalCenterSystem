using MedicalCenter.Domain.Appointments;
using MedicalCenter.Domain.Common;

using static MedicalCenter.UnitTests.Domain.TestData;

namespace MedicalCenter.UnitTests.Domain;

public class AppointmentTests
{
    private static readonly TimeSpan Hold = TimeSpan.FromMinutes(15);

    [Fact]
    public void Hold_creates_pending_appointment_that_holds_the_slot()
    {
        var slot = SlotStartingIn(TimeSpan.FromDays(2));

        var appointment = Appointment.Hold(slot, PatientId, Now, Hold);

        Assert.Equal(AppointmentStatus.PendingEligibility, appointment.Status);
        Assert.True(appointment.Status.HoldsSlot());
        Assert.Equal(Now + Hold, appointment.HoldExpiresAtUtc);
        Assert.Equal(slot.LocationId, appointment.LocationId);
        Assert.Equal(slot.DoctorId, appointment.DoctorId);
        Assert.Equal(slot.StartsAtUtc, appointment.StartsAtUtc);
    }

    [Fact]
    public void Hold_never_expires_after_the_slot_starts()
    {
        var slot = SlotStartingIn(TimeSpan.FromMinutes(5));

        var appointment = Appointment.Hold(slot, PatientId, Now, Hold);

        Assert.Equal(slot.StartsAtUtc, appointment.HoldExpiresAtUtc);
    }

    [Fact]
    public void Hold_rejects_a_slot_that_already_started()
    {
        var slot = SlotStartingIn(TimeSpan.FromMinutes(-1));

        var ex = Assert.Throws<DomainException>(() => Appointment.Hold(slot, PatientId, Now, Hold));
        Assert.Equal("slot.in_past", ex.Code);
    }

    [Fact]
    public void Hold_rejects_an_unbookable_slot_BR05()
    {
        var slot = SlotStartingIn(TimeSpan.FromDays(1));
        slot.MarkUnbookable();

        var ex = Assert.Throws<DomainException>(() => Appointment.Hold(slot, PatientId, Now, Hold));
        Assert.Equal("slot.not_bookable", ex.Code);
    }

    [Fact]
    public void Confirm_moves_pending_to_confirmed_and_clears_the_hold()
    {
        var appointment = Appointment.Hold(SlotStartingIn(TimeSpan.FromDays(1)), PatientId, Now, Hold);

        appointment.Confirm(Now.AddMinutes(1));

        Assert.Equal(AppointmentStatus.Confirmed, appointment.Status);
        Assert.Null(appointment.HoldExpiresAtUtc);
        Assert.True(appointment.Status.HoldsSlot());
    }

    [Fact]
    public void Confirm_after_the_hold_expired_is_refused()
    {
        var appointment = Appointment.Hold(SlotStartingIn(TimeSpan.FromDays(1)), PatientId, Now, Hold);

        var ex = Assert.Throws<DomainException>(() => appointment.Confirm(Now + Hold));
        Assert.Equal("appointment.hold_expired", ex.Code);
    }

    [Fact]
    public void Reject_releases_the_slot()
    {
        var appointment = Appointment.Hold(SlotStartingIn(TimeSpan.FromDays(1)), PatientId, Now, Hold);

        appointment.Reject("Not eligible", Now);

        Assert.Equal(AppointmentStatus.Rejected, appointment.Status);
        Assert.False(appointment.Status.HoldsSlot());
        Assert.Equal(1, appointment.EligibilityAttempts);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Hold_refuses_a_hold_duration_that_is_not_positive(int minutes) =>
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Appointment.Hold(SlotStartingIn(TimeSpan.FromDays(1)), PatientId, Now, TimeSpan.FromMinutes(minutes)));

    [Fact]
    public void Expire_releases_the_slot_only_after_the_hold_window()
    {
        var appointment = Appointment.Hold(SlotStartingIn(TimeSpan.FromDays(1)), PatientId, Now, Hold);

        Assert.Throws<DomainException>(() => appointment.Expire(Now.AddMinutes(14)));

        appointment.Expire(Now + Hold);
        Assert.Equal(AppointmentStatus.Expired, appointment.Status);
        Assert.False(appointment.Status.HoldsSlot());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Cancel_releases_the_slot_at_once_BR04(bool confirmFirst)
    {
        var appointment = Appointment.Hold(SlotStartingIn(TimeSpan.FromDays(1)), PatientId, Now, Hold);
        if (confirmFirst)
        {
            appointment.Confirm(Now);
        }

        appointment.Cancel(CancellationSource.Patient, Now);

        Assert.Equal(AppointmentStatus.Cancelled, appointment.Status);
        Assert.Equal(CancellationSource.Patient, appointment.CancelledBy);
        Assert.False(appointment.Status.HoldsSlot());
    }

    [Fact]
    public void Cancel_is_refused_once_the_appointment_started()
    {
        var appointment = Appointment.Hold(SlotStartingIn(TimeSpan.FromHours(2)), PatientId, Now, Hold);
        appointment.Confirm(Now);

        var ex = Assert.Throws<DomainException>(() => appointment.Cancel(CancellationSource.Patient, Now.AddHours(2)));
        Assert.Equal("appointment.already_started", ex.Code);
        Assert.Equal(AppointmentStatus.Confirmed, appointment.Status);
    }

    [Fact]
    public void Cancel_of_an_expired_hold_is_refused_so_it_resolves_as_expired()
    {
        var appointment = Appointment.Hold(SlotStartingIn(TimeSpan.FromDays(1)), PatientId, Now, Hold);

        var ex = Assert.Throws<DomainException>(() => appointment.Cancel(CancellationSource.Patient, Now + Hold));
        Assert.Equal("appointment.hold_expired", ex.Code);

        appointment.Expire(Now + Hold);
        Assert.Equal(AppointmentStatus.Expired, appointment.Status);
    }

    [Fact]
    public void Complete_requires_a_confirmed_appointment_that_has_started_BR06()
    {
        var appointment = Appointment.Hold(SlotStartingIn(TimeSpan.FromHours(2)), PatientId, Now, Hold);
        Assert.Throws<DomainException>(() => appointment.Complete(Now.AddHours(3)));

        appointment.Confirm(Now);
        Assert.Throws<DomainException>(() => appointment.Complete(Now.AddHours(1)));

        appointment.Complete(Now.AddHours(3));
        Assert.Equal(AppointmentStatus.Completed, appointment.Status);
    }

    [Fact]
    public void Terminal_states_cannot_transition()
    {
        var appointment = Appointment.Hold(SlotStartingIn(TimeSpan.FromDays(1)), PatientId, Now, Hold);
        appointment.Cancel(CancellationSource.Clinic, Now, "Doctor day off");

        Assert.Throws<DomainException>(() => appointment.Confirm(Now));
        Assert.Throws<DomainException>(() => appointment.Cancel(CancellationSource.Patient, Now));
        Assert.Throws<DomainException>(() => appointment.Complete(Now.AddDays(2)));
    }

    [Fact]
    public void Only_pending_and_confirmed_hold_a_slot()
    {
        // Mirrors the predicate of ux_appointments_active_slot (ADR-0003), which is generated from this set.
        Assert.Equal(
            [AppointmentStatus.PendingEligibility, AppointmentStatus.Confirmed],
            Enum.GetValues<AppointmentStatus>().Where(s => s.HoldsSlot()));
    }
}
