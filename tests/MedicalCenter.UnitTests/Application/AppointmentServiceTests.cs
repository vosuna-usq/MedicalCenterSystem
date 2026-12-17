using MedicalCenter.Application.Abstractions;
using MedicalCenter.Application.Appointments;
using MedicalCenter.Application.Common;
using MedicalCenter.Application.Eligibility;
using MedicalCenter.Application.Scheduling;
using MedicalCenter.Domain.Appointments;
using MedicalCenter.Domain.Common;
using MedicalCenter.Domain.Doctors;
using MedicalCenter.Domain.Locations;
using MedicalCenter.Domain.Scheduling;
using MedicalCenter.Domain.Users;

using Microsoft.Extensions.Logging.Abstractions;

namespace MedicalCenter.UnitTests.Application;

public sealed class AppointmentServiceTests
{
    // Wednesday 2026-12-16 09:00 in Mexico City.
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 15, 0, 0, TimeSpan.Zero);
    private static readonly Location Central = new(Guid.CreateVersion7(), "CEN", "Central", "Address", "America/Mexico_City");
    private static readonly Guid PatientId = Guid.CreateVersion7();

    private readonly FakeAppointments appointments = new();
    private readonly FakeDoctors doctors = new();
    private readonly FakeInsurer insurer = new();
    private readonly Doctor doctor;
    private readonly Slot tomorrow;

    public AppointmentServiceTests()
    {
        doctor = new Doctor(Central.Id, Guid.CreateVersion7(), "Ana", "Ruiz", Shift.Morning, WorkingDays.Monday | WorkingDays.Thursday, false);
        doctors.Add(doctor);
        tomorrow = new Slot(Central.Id, doctor.Id, new DateTimeOffset(2026, 12, 17, 15, 0, 0, TimeSpan.Zero), Central.TimeZoneInfo);
        appointments.Slots.Add(tomorrow);
    }

    private AppointmentService Service(ICurrentUser? user = null) => new(
        appointments,
        new FakeSchedule(Central, doctors),
        insurer,
        user ?? new FakeUser(UserRole.Patient, patientId: PatientId),
        new FixedTime(Now),
        new BookingOptions { HoldDuration = TimeSpan.FromMinutes(15) },
        NullLogger<AppointmentService>.Instance);

    [Fact]
    public async Task Booking_keeps_the_slot_held_pending_eligibility_when_the_insurer_cannot_answer()
    {
        insurer.Outcome = EligibilityOutcome.Unknown;

        var result = await Service().BookAsync(tomorrow.Id, CancellationToken.None);

        var held = Assert.Single(appointments.Appointments);
        Assert.Equal(PatientId, held.PatientId);
        Assert.Equal(AppointmentStatus.PendingEligibility, result.Status);
        Assert.Equal(Now + TimeSpan.FromMinutes(15), held.HoldExpiresAtUtc);
        Assert.Equal(1, held.EligibilityAttempts);
        Assert.Equal(9, result.LocalStart.Hour);
        Assert.Equal(TimeSpan.FromHours(-6), result.LocalStart.Offset);
        Assert.Equal(["MC-PATIENT"], insurer.Calls);
        Assert.Equal(1, appointments.Saves);
    }

    [Fact]
    public async Task Booking_an_eligible_patient_confirms_the_appointment()
    {
        insurer.Outcome = EligibilityOutcome.Eligible;

        var result = await Service().BookAsync(tomorrow.Id, CancellationToken.None);

        Assert.Equal(AppointmentStatus.Confirmed, result.Status);
        Assert.Null(result.HoldExpiresAtUtc);
        Assert.Equal(1, appointments.Saves);
    }

    [Fact]
    public async Task Booking_a_patient_who_is_not_eligible_rejects_it_and_releases_the_slot()
    {
        insurer.Outcome = EligibilityOutcome.NotEligible;

        var result = await Service().BookAsync(tomorrow.Id, CancellationToken.None);

        Assert.Equal(AppointmentStatus.Rejected, result.Status);
        Assert.Equal(EligibilityTransitions.NotEligibleReason, result.StatusReason);
        Assert.False(Assert.Single(appointments.Appointments).Status.HoldsSlot());
    }

    [Fact]
    public async Task When_the_worker_resolves_the_hold_first_booking_returns_the_workers_result()
    {
        insurer.Outcome = EligibilityOutcome.Unknown;
        appointments.StatusSavedByOtherWriter = AppointmentStatus.Confirmed;

        var result = await Service().BookAsync(tomorrow.Id, CancellationToken.None);

        // The response is read back from the store, not taken from the discarded local change.
        Assert.Equal(AppointmentStatus.Confirmed, result.Status);
        Assert.Equal(0, appointments.Saves);
    }

    [Fact]
    public async Task Only_a_patient_can_book()
    {
        await Assert.ThrowsAsync<LocationScopeViolationException>(
            () => Service(new FakeUser(UserRole.Administrator, locationId: Central.Id)).BookAsync(tomorrow.Id, CancellationToken.None));
        Assert.Empty(appointments.Appointments);
    }

    [Fact]
    public async Task A_patient_cancels_their_own_appointment_and_frees_the_slot_BR04()
    {
        var appointment = appointments.Hold(tomorrow, PatientId, Now);

        var result = await Service().CancelAsync(appointment.Id, CancellationToken.None);

        Assert.Equal(AppointmentStatus.Cancelled, result.Status);
        Assert.Equal(CancellationSource.Patient, appointment.CancelledBy);
        Assert.False(appointment.Status.HoldsSlot());
        Assert.Equal(1, appointments.Saves);
    }

    [Fact]
    public async Task Cancelling_a_lapsed_hold_expires_it_and_still_frees_the_slot()
    {
        var appointment = appointments.Hold(tomorrow, PatientId, Now.AddMinutes(-20));

        var result = await Service().CancelAsync(appointment.Id, CancellationToken.None);

        Assert.Equal(AppointmentStatus.Expired, result.Status);
        Assert.False(appointment.Status.HoldsSlot());
        Assert.Equal(1, appointments.Saves);
    }

    [Fact]
    public async Task Another_patients_appointment_is_not_found_and_not_cancelled_OI06()
    {
        var appointment = appointments.Hold(tomorrow, Guid.CreateVersion7(), Now);

        await Assert.ThrowsAsync<NotFoundException>(() => Service().CancelAsync(appointment.Id, CancellationToken.None));
        await Assert.ThrowsAsync<NotFoundException>(() => Service().GetMineAsync(appointment.Id, CancellationToken.None));

        Assert.Equal(AppointmentStatus.PendingEligibility, appointment.Status);
        Assert.Equal(0, appointments.Saves);
    }

    [Fact]
    public async Task My_appointments_are_always_filtered_by_the_patient_from_the_token_OI06()
    {
        await Service().ListMineAsync(1, 20, CancellationToken.None);

        var query = Assert.Single(appointments.Queries);
        Assert.Equal(PatientId, query.PatientId);
        Assert.Equal(21, query.Take); // one more than the page, to know whether there is another
    }

    [Fact]
    public async Task Search_defaults_to_a_week_and_reports_whether_more_pages_exist()
    {
        appointments.SearchResultSize = 3;

        var page = await Service().SearchSlotsAsync(new SlotSearchCriteria(null, null, null, null, null, 1, 2), CancellationToken.None);

        var query = appointments.LastSearch!;
        Assert.Equal(new DateOnly(2026, 12, 15), query.FirstDate);
        Assert.Equal(new DateOnly(2026, 12, 22), query.LastDate); // today (Mexico City) plus 6 days is fully covered
        Assert.Equal(Now, query.AfterUtc);
        Assert.Equal(3, query.Take);
        Assert.Equal(2, page.Items.Count);
        Assert.True(page.HasMore);
    }

    [Theory]
    [InlineData("2026-12-20", "2026-12-18", "search.invalid_range")]
    [InlineData("2026-12-16", "2027-01-31", "search.range_too_wide")]
    [InlineData("2026-12-01", "2026-12-05", "search.date_out_of_range")]
    [InlineData("2028-01-01", "2028-01-02", "search.date_out_of_range")]
    public async Task Search_rejects_bad_date_ranges(string from, string to, string code)
    {
        var ex = await Assert.ThrowsAsync<DomainException>(() => Service().SearchSlotsAsync(
            new SlotSearchCriteria(null, null, null, DateOnly.Parse(from, System.Globalization.CultureInfo.InvariantCulture),
                DateOnly.Parse(to, System.Globalization.CultureInfo.InvariantCulture)),
            CancellationToken.None));
        Assert.Equal(code, ex.Code);
    }

    [Theory]
    [InlineData(0, 20)]
    [InlineData(1, 0)]
    [InlineData(1, 101)]
    public async Task Search_rejects_bad_paging(int page, int pageSize)
    {
        var ex = await Assert.ThrowsAsync<DomainException>(() => Service().SearchSlotsAsync(
            new SlotSearchCriteria(null, null, null, null, null, page, pageSize), CancellationToken.None));
        Assert.Equal("paging.invalid", ex.Code);
    }

    [Fact]
    public async Task Completing_an_appointment_outside_the_location_is_not_found_BR06()
    {
        var admin = new FakeUser(UserRole.Administrator, locationId: Central.Id);
        await Assert.ThrowsAsync<NotFoundException>(() => Service(admin).CompleteAsync(Guid.CreateVersion7(), CancellationToken.None));
    }

    [Fact]
    public async Task The_location_listing_uses_clinic_local_dates()
    {
        var admin = new FakeUser(UserRole.Administrator, locationId: Central.Id);

        await Service(admin).ListForLocationAsync(
            new LocationAppointmentsCriteria(null, null, doctor.Id, AppointmentStatus.Confirmed), CancellationToken.None);

        var query = Assert.Single(appointments.Queries);
        Assert.Equal(new DateOnly(2026, 12, 16), query.FirstDate);
        Assert.Equal(new DateOnly(2026, 12, 22), query.LastDate);
        Assert.Equal(doctor.Id, query.DoctorId);
        Assert.Equal([AppointmentStatus.Confirmed], query.Statuses);
        Assert.Null(query.PatientId);
    }

    [Fact]
    public async Task A_doctor_sees_their_own_week_with_the_patient_name_on_booked_slots_BR08()
    {
        var schedule = new FakeSchedule(Central, doctors);
        schedule.Slots.Add(tomorrow);
        var held = appointments.Hold(tomorrow, PatientId, Now);
        var user = new FakeUser(UserRole.Doctor, locationId: Central.Id, doctorId: doctor.Id);
        var scheduleService = new ScheduleService(doctors, schedule, user, new FixedTime(Now), NullLogger<ScheduleService>.Instance);
        var agenda = new DoctorAgendaService(scheduleService, Service(user), user);

        var week = await agenda.GetMyWeekAsync(null, CancellationToken.None);

        Assert.Equal(doctor.Id, week.DoctorId);
        var thursday = week.Days[3];
        var slot = Assert.Single(thursday.Slots);
        Assert.Equal(held.Id, slot.Appointment!.Id);
        Assert.Equal("Pat Ient", slot.Appointment.PatientName);
        Assert.Equal(doctor.Id, appointments.Queries.Single().DoctorId);
    }

    [Fact]
    public async Task A_doctor_account_without_a_doctor_cannot_read_a_schedule()
    {
        var user = new FakeUser(UserRole.Doctor, locationId: Central.Id);
        var scheduleService = new ScheduleService(
            doctors, new FakeSchedule(Central, doctors), user, new FixedTime(Now), NullLogger<ScheduleService>.Instance);

        await Assert.ThrowsAsync<LocationScopeViolationException>(
            () => new DoctorAgendaService(scheduleService, Service(user), user).GetMyWeekAsync(null, CancellationToken.None));
    }

    private sealed class FakeUser(UserRole role, Guid? locationId = null, Guid? patientId = null, Guid? doctorId = null) : ICurrentUser
    {
        public bool IsSystem => false;
        public Guid? UserId { get; } = Guid.CreateVersion7();
        public UserRole? Role => role;
        public Guid? LocationId => locationId;
        public Guid? DoctorId => doctorId;
        public Guid? PatientId => patientId;
        public LocationScope LocationScope => locationId is { } id ? LocationScope.For(id) : LocationScope.All;
    }

    /// <summary>In-memory appointments that honour the filters the service relies on (patient, doctor, id).</summary>
    private sealed class FakeAppointments : IAppointmentRepository
    {
        public List<Slot> Slots { get; } = [];
        public List<Appointment> Appointments { get; } = [];
        public List<AppointmentQuery> Queries { get; } = [];
        public SlotSearchQuery? LastSearch { get; private set; }
        public int SearchResultSize { get; set; }
        public int Saves { get; private set; }
        public AppointmentStatus? StatusSavedByOtherWriter { get; set; }
        private Dictionary<Guid, AppointmentStatus> StoredStatus { get; } = [];

        public Appointment Hold(Slot slot, Guid patientId, DateTimeOffset nowUtc)
        {
            var appointment = Appointment.Hold(slot, patientId, nowUtc, TimeSpan.FromMinutes(15));
            Appointments.Add(appointment);
            return appointment;
        }

        public Task<IReadOnlyList<AvailableSlotRow>> SearchAvailableSlotsAsync(SlotSearchQuery query, CancellationToken cancellationToken)
        {
            LastSearch = query;
            return Task.FromResult<IReadOnlyList<AvailableSlotRow>>([.. Enumerable.Range(0, SearchResultSize).Select(i => new AvailableSlotRow(
                Guid.CreateVersion7(), Central.Id, Central.Name, Central.TimeZone, Guid.CreateVersion7(), "Ana", "Ruiz",
                Guid.CreateVersion7(), "Cardiology", Now.AddHours(i + 1), Now.AddHours(i + 2)))]);
        }

        public Task<Appointment> HoldSlotAsync(Guid slotId, DateTimeOffset nowUtc, Func<Slot, Appointment> hold, CancellationToken cancellationToken)
        {
            var slot = Slots.Find(s => s.Id == slotId) ?? throw new NotFoundException("Slot");
            var appointment = hold(slot);
            Appointments.Add(appointment);
            return Task.FromResult(appointment);
        }

        public Task<Appointment?> FindAsync(Guid appointmentId, CancellationToken cancellationToken) =>
            Task.FromResult(Appointments.Find(a => a.Id == appointmentId));

        public Task<IReadOnlyList<AppointmentRow>> ListAsync(AppointmentQuery query, CancellationToken cancellationToken)
        {
            Queries.Add(query);
            return Task.FromResult<IReadOnlyList<AppointmentRow>>([.. Appointments
                .Where(a => (query.Id is null || a.Id == query.Id)
                    && (query.PatientId is null || a.PatientId == query.PatientId)
                    && (query.DoctorId is null || a.DoctorId == query.DoctorId))
                .Take(query.Take)
                .Select(a => new AppointmentRow(
                    a.Id, StoredStatus.GetValueOrDefault(a.Id, a.Status), a.SlotId, a.LocationId, Central.Name, Central.TimeZone, a.DoctorId, "Ana", "Ruiz",
                    "Cardiology", a.PatientId, "Pat", "Ient", a.StartsAtUtc, a.StartsAtUtc + Slot.Duration,
                    a.HoldExpiresAtUtc, a.CancelledBy, a.StatusReason))]);
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken)
        {
            Saves++;
            return Task.CompletedTask;
        }

        public Task<bool> TrySaveTransitionAsync(Appointment appointment, CancellationToken cancellationToken)
        {
            if (StatusSavedByOtherWriter is { } other)
            {
                // Another writer won the xmin race: the stored row holds its status, and this change is discarded.
                StoredStatus[appointment.Id] = other;
                return Task.FromResult(false);
            }

            Saves++;
            return Task.FromResult(true);
        }

        public Task<string?> FindMedicalIdAsync(Guid patientId, CancellationToken cancellationToken) =>
            Task.FromResult<string?>(patientId == PatientId ? "MC-PATIENT" : null);

        public Task<IReadOnlyList<Appointment>> ExpireLapsedHoldsAsync(DateTimeOffset nowUtc, int batchSize, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<PendingEligibilityCheck>> ClaimPendingChecksAsync(
            DateTimeOffset nowUtc, TimeSpan lease, int batchSize, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class FakeInsurer : IEligibilityClient
    {
        public EligibilityOutcome Outcome { get; set; }
        public List<string> Calls { get; } = [];

        public Task<EligibilityOutcome> CheckAsync(string medicalId, CancellationToken cancellationToken)
        {
            Calls.Add(medicalId);
            return Task.FromResult(Outcome);
        }
    }
}
