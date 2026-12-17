using System.Net;
using System.Net.Http.Json;

using MedicalCenter.Infrastructure.Persistence.Seed;

using static MedicalCenter.IntegrationTests.TestApi;

namespace MedicalCenter.IntegrationTests;

/// <summary>
/// ADR-0004 end to end: the real resilience pipeline and reconciliation worker against Postgres, with the insurer
/// down, timing out, recovering and answering "not eligible". The slot must never stay blocked.
/// </summary>
[Collection(SharedApi.Name)]
public sealed class EligibilityTests(ApiFactory api) : IAsyncLifetime
{
    public Task InitializeAsync() => Task.CompletedTask;

    public Task DisposeAsync()
    {
        api.Insurer.Current = FakeInsurer.Mode.Down; // what every other test expects
        return Task.CompletedTask;
    }

    [Fact]
    public async Task An_eligible_patient_is_confirmed_at_once_with_201()
    {
        api.Insurer.Current = FakeInsurer.Mode.Answering;
        var (patient, slot) = await FreeSlotAsync("patient041@medicalcenter.local");

        var response = await BookAsync(patient, slot.SlotId);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var appointment = (await response.Content.ReadFromJsonAsync<AppointmentItem>())!;
        Assert.Equal("Confirmed", appointment.Status);
        Assert.EndsWith($"/appointments/{appointment.Id}", response.Headers.Location!.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_patient_who_is_not_eligible_gets_422_and_the_slot_is_free_again()
    {
        api.Insurer.Current = FakeInsurer.Mode.Answering;
        var (patient, slot) = await FreeSlotAsync("patient040@medicalcenter.local"); // MC-000040X

        var response = await BookAsync(patient, slot.SlotId);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType!.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<Problem>();
        Assert.Equal("appointment.insurance_not_eligible", problem!.Code);
        Assert.Equal("Rejected", await StatusAsync(problem.AppointmentId));

        var other = await api.SignInAsync("patient042@medicalcenter.local");
        Assert.Equal(HttpStatusCode.Created, (await BookAsync(other, slot.SlotId)).StatusCode);
    }

    [Theory]
    [InlineData(FakeInsurer.Mode.Down)]
    [InlineData(FakeInsurer.Mode.TimingOut)]
    public async Task With_the_insurer_unavailable_the_slot_is_held_and_released_once_the_hold_lapses(FakeInsurer.Mode mode)
    {
        api.Insurer.Current = mode;
        var (patient, slot) = await FreeSlotAsync("patient043@medicalcenter.local");

        var response = await BookAsync(patient, slot.SlotId);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var held = (await response.Content.ReadFromJsonAsync<AppointmentItem>())!;
        Assert.Equal("PendingEligibility", held.Status);
        Assert.NotNull(response.Headers.Location);
        var other = await api.SignInAsync("patient044@medicalcenter.local");
        Assert.Equal(HttpStatusCode.Conflict, (await BookAsync(other, slot.SlotId)).StatusCode);

        // The insurer still doesn't answer, and the hold runs out.
        await api.ScalarAsOwnerAsync<object>(
            "UPDATE appointments SET hold_expires_at_utc = now() - interval '1 second' WHERE id = $1", held.Id);
        var pass = await api.RunEligibilityPassAsync();

        Assert.True(pass.Expired >= 1);
        Assert.Equal("Expired", await StatusAsync(held.Id));
        Assert.Equal(HttpStatusCode.Accepted, (await BookAsync(other, slot.SlotId)).StatusCode);
    }

    [Fact]
    public async Task Once_the_insurer_recovers_the_worker_confirms_the_pending_booking()
    {
        api.Insurer.Current = FakeInsurer.Mode.Down;
        var (patient, slot) = await FreeSlotAsync("patient045@medicalcenter.local");
        var held = await BookOrFailAsync(patient, slot.SlotId);
        Assert.Equal(1, await api.ScalarAsOwnerAsync<int>("SELECT eligibility_attempts FROM appointments WHERE id = $1", held.Id));

        api.Insurer.Current = FakeInsurer.Mode.Answering;
        // The worker leaves a hold alone for one interval after its last insurer call; let that lease run out.
        await api.ScalarAsOwnerAsync<object>(
            """
            UPDATE appointments
            SET created_at_utc = created_at_utc - interval '10 minutes',
                last_eligibility_attempt_at_utc = last_eligibility_attempt_at_utc - interval '10 minutes'
            WHERE id = $1
            """,
            held.Id);
        var pass = await api.RunEligibilityPassAsync();

        Assert.True(pass.Confirmed >= 1);
        var current = await patient.GetFromJsonAsync<AppointmentItem>($"/appointments/{held.Id}");
        Assert.Equal("Confirmed", current!.Status);
    }

    [Fact]
    public async Task The_worker_does_not_re_check_a_hold_whose_lease_is_still_running()
    {
        api.Insurer.Current = FakeInsurer.Mode.Down;
        var (patient, slot) = await FreeSlotAsync("patient046@medicalcenter.local");
        var held = await BookOrFailAsync(patient, slot.SlotId);

        api.Insurer.Current = FakeInsurer.Mode.Answering;
        await api.RunEligibilityPassAsync();

        // Booked moments ago: the booking's own call counts as the lease, so this pass skipped it.
        Assert.Equal("PendingEligibility", await StatusAsync(held.Id));
    }

    private Task<string?> StatusAsync(Guid appointmentId) =>
        api.ScalarAsOwnerAsync<string>("SELECT status FROM appointments WHERE id = $1", appointmentId);

    /// <summary>A free slot two weeks ahead at the central clinic, and the patient who will book it.</summary>
    private async Task<(HttpClient Patient, SlotItem Slot)> FreeSlotAsync(string email)
    {
        var admin = await api.SignInAsync("admin.cen@medicalcenter.local");
        var monday = Monday(2);
        await GenerateWeekAsync(admin, monday);
        var patient = await api.SignInAsync(email);
        var slots = await SearchAsync(
            patient, $"locationId={SeedIds.CentralLocation}&from={Iso(monday)}&to={Iso(monday.AddDays(5))}&pageSize=1");
        return (patient, slots[0]);
    }

    private sealed record Problem(string Code, Guid AppointmentId);
}
