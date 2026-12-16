using System.Net;
using System.Net.Http.Json;

using MedicalCenter.Infrastructure.Persistence.Seed;

using static MedicalCenter.IntegrationTests.TestApi;

namespace MedicalCenter.IntegrationTests;

/// <summary>ADR-0003 against a real database: the partial unique index, the slot share lock and the day-off race.</summary>
[Collection(SharedApi.Name)]
public sealed class BookingConcurrencyTests(ApiFactory api)
{
    [Fact]
    public async Task Exactly_one_of_simultaneous_bookings_of_a_slot_succeeds_BR03()
    {
        var admin = await api.SignInAsync("admin.cen@medicalcenter.local");
        var monday = Monday(1);
        await GenerateWeekAsync(admin, monday);

        var patients = await Task.WhenAll(
            Enumerable.Range(2, 8).Select(i => api.SignInAsync($"patient{i:000}@medicalcenter.local")));
        var slots = await SearchAsync(
            patients[0], $"locationId={SeedIds.CentralLocation}&from={Iso(monday)}&to={Iso(monday.AddDays(5))}&pageSize=5");
        Assert.Equal(5, slots.Count);

        foreach (var slot in slots)
        {
            // Every patient fires at once; the database lets exactly one hold the slot.
            using var start = new SemaphoreSlim(0);
            var attempts = patients.Select(async p =>
            {
                await start.WaitAsync();
                return (await BookAsync(p, slot.SlotId)).StatusCode;
            }).ToList();
            start.Release(patients.Length);
            var results = await Task.WhenAll(attempts);

            Assert.Single(results, s => s == HttpStatusCode.Accepted);
            Assert.All(results.Where(s => s != HttpStatusCode.Accepted), s => Assert.Equal(HttpStatusCode.Conflict, s));
            Assert.Equal(1L, await api.ScalarAsOwnerAsync<long>(
                "SELECT count(*) FROM appointments WHERE slot_id = $1 AND status IN ('PendingEligibility', 'Confirmed')",
                slot.SlotId));
        }
    }

    [Fact]
    public async Task Cancelling_releases_the_slot_at_once_BR04()
    {
        var admin = await api.SignInAsync("admin.nte@medicalcenter.local");
        var monday = Monday(1);
        await GenerateWeekAsync(admin, monday);
        var first = await api.SignInAsync("patient030@medicalcenter.local");
        var second = await api.SignInAsync("patient031@medicalcenter.local");
        var slot = (await SearchAsync(
            first, $"locationId={SeedIds.NorthLocation}&from={Iso(monday)}&to={Iso(monday.AddDays(5))}&pageSize=1"))[0];

        var booked = await BookOrFailAsync(first, slot.SlotId);
        Assert.Equal(HttpStatusCode.Conflict, (await BookAsync(second, slot.SlotId)).StatusCode);

        var cancel = await first.PostAsync($"/appointments/{booked.Id}/cancel", null);
        Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);

        Assert.Equal(HttpStatusCode.Accepted, (await BookAsync(second, slot.SlotId)).StatusCode);
    }

    [Fact]
    public async Task A_lapsed_pending_hold_does_not_block_the_slot()
    {
        var admin = await api.SignInAsync("admin.wst@medicalcenter.local");
        var monday = Monday(1);
        await GenerateWeekAsync(admin, monday);
        var first = await api.SignInAsync("patient032@medicalcenter.local");
        var second = await api.SignInAsync("patient033@medicalcenter.local");
        var slot = (await SearchAsync(
            first, $"locationId={SeedIds.WestLocation}&from={Iso(monday)}&to={Iso(monday.AddDays(5))}&pageSize=1"))[0];
        var held = await BookOrFailAsync(first, slot.SlotId);

        // The insurer never answered and no worker ran: the hold lapsed while still PendingEligibility.
        await api.ScalarAsOwnerAsync<object>(
            "UPDATE appointments SET hold_expires_at_utc = now() - interval '1 minute' WHERE id = $1", held.Id);

        var free = await SearchAsync(
            second, $"doctorId={slot.DoctorId}&from={Iso(monday)}&to={Iso(monday.AddDays(5))}&pageSize=100");
        Assert.Contains(free, s => s.SlotId == slot.SlotId);
        await BookOrFailAsync(second, slot.SlotId);
        Assert.Equal("Expired", await api.ScalarAsOwnerAsync<string>("SELECT status FROM appointments WHERE id = $1", held.Id));
    }

    /// <summary>
    /// BR-05 racing BR-03: bookings on a date and a day off for that date arrive together. Whatever the order, no
    /// appointment may still hold a slot on the day off, and every booking that got in was cancelled by the clinic.
    /// </summary>
    [Fact]
    public async Task A_day_off_racing_bookings_leaves_no_appointment_holding_a_slot_that_day_BR05()
    {
        var admin = await api.SignInAsync("admin.cen@medicalcenter.local");
        var monday = Monday(2);
        await GenerateWeekAsync(admin, monday);
        var patients = await Task.WhenAll(
            Enumerable.Range(40, 8).Select(i => api.SignInAsync($"patient{i:000}@medicalcenter.local")));

        var week = await SearchAsync(
            patients[0], $"locationId={SeedIds.CentralLocation}&from={Iso(monday)}&to={Iso(monday.AddDays(5))}&pageSize=100");
        var doctorId = week[0].DoctorId;
        var days = week.Where(s => s.DoctorId == doctorId)
            .GroupBy(s => DateOnly.FromDateTime(s.LocalStart.DateTime))
            .Take(3)
            .ToList();
        Assert.NotEmpty(days);

        foreach (var day in days)
        {
            using var start = new SemaphoreSlim(0);
            var bookings = day.Zip(patients).Select(async pair =>
            {
                await start.WaitAsync();
                return (await BookAsync(pair.Second, pair.First.SlotId)).StatusCode;
            }).ToList();
            var dayOff = Task.Run(async () =>
            {
                await start.WaitAsync();
                return await admin.PostAsJsonAsync($"/admin/doctors/{doctorId}/days-off", new { date = Iso(day.Key), reason = "Race" });
            });
            start.Release(bookings.Count + 1);

            var bookingResults = await Task.WhenAll(bookings);
            var dayOffResponse = await dayOff;
            Assert.Equal(HttpStatusCode.Created, dayOffResponse.StatusCode);
            var outcome = await dayOffResponse.Content.ReadFromJsonAsync<DayOffOutcome>();

            // A booking either got in before the day off (then it was cancelled) or saw the slot unbookable (422).
            Assert.All(bookingResults, s => Assert.Contains(s, new[] { HttpStatusCode.Accepted, HttpStatusCode.UnprocessableEntity }));
            Assert.Equal(bookingResults.Count(s => s == HttpStatusCode.Accepted), outcome!.CancelledAppointmentIds.Count);

            Assert.Equal(0L, await api.ScalarAsOwnerAsync<long>(
                """
                SELECT count(*) FROM appointments a JOIN slots s ON s.id = a.slot_id
                WHERE s.doctor_id = $1 AND s.local_date = $2 AND a.status IN ('PendingEligibility', 'Confirmed')
                """,
                doctorId, day.Key));

            // OI-08: each clinic cancellation left a notification for the patient.
            Assert.Equal((long)outcome.CancelledAppointmentIds.Count, await api.ScalarAsOwnerAsync<long>(
                "SELECT count(*) FROM notifications WHERE appointment_id = ANY($1)",
                outcome.CancelledAppointmentIds.ToArray()));
        }
    }

    private sealed record DayOffOutcome(int SlotsBlocked, IReadOnlyList<Guid> CancelledAppointmentIds);
}
