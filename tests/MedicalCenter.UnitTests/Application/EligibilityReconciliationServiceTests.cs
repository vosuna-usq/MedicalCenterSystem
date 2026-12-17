using MedicalCenter.Application.Abstractions;
using MedicalCenter.Application.Appointments;
using MedicalCenter.Application.Eligibility;
using MedicalCenter.Domain.Appointments;
using MedicalCenter.Domain.Users;
using MedicalCenter.UnitTests.Domain;

using Microsoft.Extensions.Logging.Abstractions;

namespace MedicalCenter.UnitTests.Application;

public sealed class EligibilityReconciliationServiceTests
{
    private static readonly DateTimeOffset Now = TestData.Now;

    private readonly WorkerAppointments appointments = new();
    private readonly ScriptedInsurer insurer = new();

    private EligibilityReconciliationService Service(ICurrentUser? user = null) => new(
        appointments,
        insurer,
        user ?? new SystemCurrentUser(),
        new FixedTime(Now),
        new EligibilityReconciliationOptions(),
        NullLogger<EligibilityReconciliationService>.Instance);

    [Fact]
    public async Task Refuses_to_run_as_anyone_but_the_system_user()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => Service(new PatientUser()).RunOnceAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Expires_lapsed_holds_so_their_slots_are_free_OI16()
    {
        var lapsed = appointments.Pending("MC-1", bookedAgo: TimeSpan.FromMinutes(20));

        var result = await Service().RunOnceAsync(CancellationToken.None);

        Assert.Equal(AppointmentStatus.Expired, lapsed.Status);
        Assert.False(lapsed.Status.HoldsSlot());
        Assert.Equal(1, result.Expired);
        Assert.Empty(insurer.Calls); // an expired hold is not worth asking about
    }

    [Theory]
    [InlineData(EligibilityOutcome.Eligible, AppointmentStatus.Confirmed)]
    [InlineData(EligibilityOutcome.NotEligible, AppointmentStatus.Rejected)]
    [InlineData(EligibilityOutcome.Unknown, AppointmentStatus.PendingEligibility)]
    public async Task Re_checks_pending_holds_and_applies_the_insurers_answer(EligibilityOutcome outcome, AppointmentStatus expected)
    {
        var pending = appointments.Pending("MC-2", bookedAgo: TimeSpan.FromMinutes(2));
        insurer.Answers["MC-2"] = outcome;

        var result = await Service().RunOnceAsync(CancellationToken.None);

        Assert.Equal(expected, pending.Status);
        Assert.Equal(["MC-2"], insurer.Calls);
        Assert.Equal(1, pending.EligibilityAttempts);
        Assert.Equal(1, result.Confirmed + result.Rejected + result.StillPending);
    }

    [Fact]
    public async Task One_hold_that_cannot_be_checked_does_not_stop_the_rest_of_the_batch()
    {
        var blank = appointments.Pending("", bookedAgo: TimeSpan.FromMinutes(2));
        var throwing = appointments.Pending("MC-BUG", bookedAgo: TimeSpan.FromMinutes(2));
        var fine = appointments.Pending("MC-5", bookedAgo: TimeSpan.FromMinutes(2));
        insurer.Answers["MC-5"] = EligibilityOutcome.Eligible;
        insurer.Throws.Add("MC-BUG");

        var result = await Service().RunOnceAsync(CancellationToken.None);

        Assert.Equal(AppointmentStatus.Confirmed, fine.Status);
        Assert.Equal(AppointmentStatus.PendingEligibility, blank.Status);
        Assert.Equal(AppointmentStatus.PendingEligibility, throwing.Status);
        Assert.Equal(1, result.Confirmed);
        Assert.Equal(2, result.StillPending);
        Assert.DoesNotContain("", insurer.Calls);
    }

    [Fact]
    public async Task Leaves_a_hold_alone_that_the_patient_cancelled_while_the_insurer_was_asked()
    {
        var pending = appointments.Pending("MC-3", bookedAgo: TimeSpan.FromMinutes(2));
        insurer.Answers["MC-3"] = EligibilityOutcome.Eligible;
        insurer.WhileAsking = () => pending.Cancel(CancellationSource.Patient, Now);

        var result = await Service().RunOnceAsync(CancellationToken.None);

        Assert.Equal(AppointmentStatus.Cancelled, pending.Status);
        Assert.Equal(1, result.Skipped);
        Assert.Equal(0, appointments.TransitionsSaved);
    }

    [Fact]
    public async Task A_lost_concurrency_race_is_skipped_not_failed()
    {
        appointments.Pending("MC-4", bookedAgo: TimeSpan.FromMinutes(2));
        insurer.Answers["MC-4"] = EligibilityOutcome.Eligible;
        appointments.LoseNextSave = true;

        var result = await Service().RunOnceAsync(CancellationToken.None);

        Assert.Equal(1, result.Skipped);
        Assert.Equal(0, result.Confirmed);
    }

    [Fact]
    public void A_hold_that_lapsed_during_the_call_expires_even_if_the_insurer_says_eligible()
    {
        var appointment = Appointment.Hold(TestData.SlotStartingIn(TimeSpan.FromDays(1)), TestData.PatientId, Now, TimeSpan.FromMinutes(15));

        EligibilityTransitions.Apply(appointment, EligibilityOutcome.Eligible, Now.AddMinutes(16));

        Assert.Equal(AppointmentStatus.Expired, appointment.Status);
    }

    [Fact]
    public void A_not_eligible_answer_rejects_even_a_lapsed_hold()
    {
        var appointment = Appointment.Hold(TestData.SlotStartingIn(TimeSpan.FromDays(1)), TestData.PatientId, Now, TimeSpan.FromMinutes(15));

        EligibilityTransitions.Apply(appointment, EligibilityOutcome.NotEligible, Now.AddMinutes(16));

        Assert.Equal(AppointmentStatus.Rejected, appointment.Status);
    }

    private sealed class PatientUser : ICurrentUser
    {
        public bool IsSystem => false;
        public Guid? UserId => Guid.Empty;
        public UserRole? Role => UserRole.Patient;
        public Guid? LocationId => null;
        public Guid? DoctorId => null;
        public Guid? PatientId => TestData.PatientId;
        public LocationScope LocationScope => LocationScope.All;
    }

    private sealed class ScriptedInsurer : IEligibilityClient
    {
        public Dictionary<string, EligibilityOutcome> Answers { get; } = [];
        public List<string> Calls { get; } = [];
        public Action? WhileAsking { get; set; }
        public HashSet<string> Throws { get; } = [];

        public Task<EligibilityOutcome> CheckAsync(string medicalId, CancellationToken cancellationToken)
        {
            lock (Calls)
            {
                Calls.Add(medicalId);
            }

            WhileAsking?.Invoke();
            if (Throws.Contains(medicalId))
            {
                throw new InvalidOperationException("Simulated client bug.");
            }

            return Task.FromResult(Answers.GetValueOrDefault(medicalId));
        }
    }

    /// <summary>The worker's half of the repository, with the claim rules of the real one (expiry, lease).</summary>
    private sealed class WorkerAppointments : IAppointmentRepository
    {
        private readonly Dictionary<Guid, string> medicalIds = [];
        private readonly List<Appointment> rows = [];

        public int TransitionsSaved { get; private set; }
        public bool LoseNextSave { get; set; }

        public Appointment Pending(string medicalId, TimeSpan bookedAgo)
        {
            var appointment = Appointment.Hold(
                TestData.SlotStartingIn(TimeSpan.FromDays(1)), TestData.PatientId, Now - bookedAgo, TimeSpan.FromMinutes(15));
            rows.Add(appointment);
            medicalIds[appointment.Id] = medicalId;
            return appointment;
        }

        public Task<IReadOnlyList<Appointment>> ExpireLapsedHoldsAsync(DateTimeOffset nowUtc, int batchSize, CancellationToken cancellationToken)
        {
            var lapsed = rows.Where(a => a.IsHoldExpired(nowUtc)).Take(batchSize).ToList();
            lapsed.ForEach(a => a.Expire(nowUtc));
            return Task.FromResult<IReadOnlyList<Appointment>>(lapsed);
        }

        public Task<IReadOnlyList<PendingEligibilityCheck>> ClaimPendingChecksAsync(
            DateTimeOffset nowUtc, TimeSpan lease, int batchSize, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<PendingEligibilityCheck>>([.. rows
                .Where(a => a.Status == AppointmentStatus.PendingEligibility && !a.IsHoldExpired(nowUtc)
                    && (a.LastEligibilityAttemptAtUtc ?? a.CreatedAtUtc) <= nowUtc - lease)
                .Take(batchSize)
                .Select(a => new PendingEligibilityCheck(a.Id, medicalIds[a.Id]))]);

        public Task<Appointment?> FindAsync(Guid appointmentId, CancellationToken cancellationToken) =>
            Task.FromResult(rows.Find(a => a.Id == appointmentId));

        public Task<bool> TrySaveTransitionAsync(Appointment appointment, CancellationToken cancellationToken)
        {
            if (LoseNextSave)
            {
                LoseNextSave = false;
                return Task.FromResult(false);
            }

            TransitionsSaved++;
            return Task.FromResult(true);
        }

        public Task<IReadOnlyList<AvailableSlotRow>> SearchAvailableSlotsAsync(SlotSearchQuery query, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<Appointment> HoldSlotAsync(
            Guid slotId, DateTimeOffset nowUtc, Func<MedicalCenter.Domain.Scheduling.Slot, Appointment> hold, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<AppointmentRow>> ListAsync(AppointmentQuery query, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task SaveChangesAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<string?> FindMedicalIdAsync(Guid patientId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
