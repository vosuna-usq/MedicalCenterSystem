using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using MedicalCenter.Application.Abstractions;
using MedicalCenter.Infrastructure;
using MedicalCenter.Infrastructure.Persistence;
using MedicalCenter.Infrastructure.Persistence.Seed;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Npgsql;

using static MedicalCenter.IntegrationTests.TestApi;

namespace MedicalCenter.IntegrationTests;

/// <summary>
/// OI-28: every change to an appointment, a day off or a doctor leaves an audit row naming who made it, written in the
/// same transaction; the API's database role can only append to the trail, and nobody can rewrite it.
/// Uses the West Coast location, five weeks ahead, and patients 051–055, which no other test touches.
/// </summary>
[Collection(SharedApi.Name)]
public sealed class AuditTrailTests(ApiFactory api) : IAsyncLifetime
{
    public Task InitializeAsync() => Task.CompletedTask;

    public Task DisposeAsync()
    {
        api.Insurer.Current = FakeInsurer.Mode.Down; // what every other test expects
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Booking_the_insurer_answer_and_cancelling_are_each_audited_with_the_patient_as_actor()
    {
        api.Insurer.Current = FakeInsurer.Mode.Answering;
        var (patient, slot) = await FreeWestSlotAsync("patient051@medicalcenter.local", dayOffset: 0);
        var me = await MeAsync(patient);

        var response = await BookAsync(patient, slot.SlotId);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var booked = (await response.Content.ReadFromJsonAsync<AppointmentItem>())!;
        Assert.Equal(HttpStatusCode.OK, (await patient.PostAsync($"/appointments/{booked.Id}/cancel", null)).StatusCode);

        var trail = await TrailAsync(booked.Id);
        Assert.Collection(
            trail,
            created =>
            {
                Assert.Equal(("Created", "Patient", me.UserId), (created.Action, created.ActorRole, created.ActorUserId));
                Assert.Equal(SeedIds.WestLocation, created.LocationId);
                Assert.Equal("PendingEligibility", created.Changes.GetProperty("Status").GetString());
                Assert.Equal(me.PatientId, created.Changes.GetProperty("PatientId").GetGuid());
                Assert.False(created.Changes.TryGetProperty("Version", out _)); // xmin isn't a business value
            },
            confirmed =>
            {
                Assert.Equal(("Updated", "Patient", me.UserId), (confirmed.Action, confirmed.ActorRole, confirmed.ActorUserId));
                AssertChange(confirmed, "Status", "PendingEligibility", "Confirmed");
            },
            cancelled =>
            {
                Assert.Equal(("Updated", "Patient", me.UserId), (cancelled.Action, cancelled.ActorRole, cancelled.ActorUserId));
                AssertChange(cancelled, "Status", "Confirmed", "Cancelled");
                AssertChange(cancelled, "CancelledBy", null, "Patient");
            });
        Assert.All(trail, row => Assert.Matches("^[0-9a-f]{32}$", row.TraceId));
    }

    [Fact]
    public async Task The_worker_expiring_a_hold_is_audited_as_the_system_and_its_lease_stamps_are_not()
    {
        api.Insurer.Current = FakeInsurer.Mode.Down;
        var (patient, slot) = await FreeWestSlotAsync("patient052@medicalcenter.local", dayOffset: 1);
        var held = await BookOrFailAsync(patient, slot.SlotId);

        // The failed insurer call stamped the attempt count and time: bookkeeping, not an audited change.
        Assert.Equal("Created", Assert.Single(await TrailAsync(held.Id)).Action);

        await api.ScalarAsOwnerAsync<object>(
            "UPDATE appointments SET hold_expires_at_utc = now() - interval '1 second' WHERE id = $1", held.Id);
        await api.RunEligibilityPassAsync();

        var expired = (await TrailAsync(held.Id))[^1];
        Assert.Equal(("Updated", "System", (Guid?)null), (expired.Action, expired.ActorRole, expired.ActorUserId));
        AssertChange(expired, "Status", "PendingEligibility", "Expired");
    }

    [Fact]
    public async Task A_day_off_is_audited_with_the_administrator_and_so_is_each_appointment_it_cancels()
    {
        var (patient, slot) = await FreeWestSlotAsync("patient053@medicalcenter.local", dayOffset: 2);
        var held = await BookOrFailAsync(patient, slot.SlotId);
        var admin = await api.SignInAsync("admin.wst@medicalcenter.local");
        var adminUser = await MeAsync(admin);

        var date = DateOnly.FromDateTime(slot.LocalStart.DateTime);
        var response = await admin.PostAsJsonAsync($"/admin/doctors/{slot.DoctorId}/days-off", new { date = Iso(date), reason = "Conference" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var dayOffId = await api.ScalarAsOwnerAsync<Guid>(
            "SELECT id FROM days_off WHERE doctor_id = $1 AND date = $2", slot.DoctorId, date);
        var dayOff = Assert.Single(await TrailAsync(dayOffId));
        Assert.Equal(("DayOff", "Created", "Administrator", adminUser.UserId), (dayOff.EntityType, dayOff.Action, dayOff.ActorRole, dayOff.ActorUserId));
        Assert.Equal("Conference", dayOff.Changes.GetProperty("Reason").GetString());

        var cancelled = (await TrailAsync(held.Id))[^1];
        Assert.Equal(("Updated", "Administrator", adminUser.UserId), (cancelled.Action, cancelled.ActorRole, cancelled.ActorUserId));
        AssertChange(cancelled, "Status", "PendingEligibility", "Cancelled");
        AssertChange(cancelled, "CancelledBy", null, "Clinic");
    }

    /// <summary>
    /// The database on its own: as app_user, a session can't read the trail, can't record a change under another
    /// account, and can't change or delete a row; the owner can't either, because of the trigger.
    /// </summary>
    [Fact]
    public async Task The_trail_is_append_only_and_pinned_to_the_session_actor_in_the_database()
    {
        var (patient, slot) = await FreeWestSlotAsync("patient054@medicalcenter.local", dayOffset: 3);
        var held = await BookOrFailAsync(patient, slot.SlotId);
        var me = await MeAsync(patient);
        var otherUser = await api.ScalarAsOwnerAsync<Guid>("SELECT id FROM users WHERE email = 'admin.wst@medicalcenter.local'");

        await using var connection = new NpgsqlConnection(api.AppUserConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await ExecuteAsync(
            connection,
            "SELECT set_config('app.location_scope', 'all', true), set_config('app.role', 'Patient', true), set_config('app.user_id', $1, true)",
            me.UserId!.Value.ToString());

        const string insert = """
            INSERT INTO audit_log (id, occurred_at_utc, location_id, actor_user_id, actor_role, entity_type, entity_id, action, changes)
            VALUES (gen_random_uuid(), now(), $1, $2, $3, 'Appointment', $4, 'Updated', '{}')
            """;

        // Its own actions, as itself: allowed.
        Assert.Equal(1, await ExecuteAsync(connection, insert, SeedIds.WestLocation, me.UserId!.Value, "Patient", held.Id));

        await AssertRefusedAsync(connection, insert, SeedIds.WestLocation, otherUser, "Patient", held.Id);           // another account
        await AssertRefusedAsync(connection, insert, SeedIds.WestLocation, me.UserId!.Value, "Administrator", held.Id); // another role
        await AssertRefusedAsync(connection, "SELECT count(*) FROM audit_log");
        await AssertRefusedAsync(connection, "UPDATE audit_log SET actor_role = 'System'");
        await AssertRefusedAsync(connection, "DELETE FROM audit_log");
        await transaction.RollbackAsync(); // its insert would hold off the owner's TRUNCATE below

        await using var owner = new NpgsqlConnection(api.OwnerConnectionString);
        await owner.OpenAsync();
        await using var ownerTransaction = await owner.BeginTransactionAsync();
        await AssertRefusedAsync(owner, "UPDATE audit_log SET actor_role = 'System' WHERE entity_id = $1", held.Id);
        await AssertRefusedAsync(owner, "DELETE FROM audit_log WHERE entity_id = $1", held.Id);
        await AssertRefusedAsync(owner, "TRUNCATE audit_log");
    }

    /// <summary>
    /// A save that loses an xmin race (the worker against a patient's cancel) is recovered from on the same context.
    /// Its audit entries must go with it, or the next save would record a change that never happened.
    /// </summary>
    [Fact]
    public async Task A_save_that_fails_leaves_no_audit_entry_behind_for_the_next_save()
    {
        var (patient, slot) = await FreeWestSlotAsync("patient055@medicalcenter.local", dayOffset: 4);
        var held = await BookOrFailAsync(patient, slot.SlotId);
        var before = (await TrailAsync(held.Id)).Count;

        await using var provider = SystemServices();
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MedicalCenterDbContext>();
        var appointment = await db.Appointments.SingleAsync(a => a.Id == held.Id);

        // Someone else changes the row first, so this context's xmin is stale.
        await api.ScalarAsOwnerAsync<object>("UPDATE appointments SET status_reason = 'Raced' WHERE id = $1", held.Id);
        db.Entry(appointment).Property(a => a.StatusReason).CurrentValue = "Lost the race";
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => db.SaveChangesAsync());

        // What AppointmentRepository does after losing: forget the appointment and carry on with the context.
        db.Entry(appointment).State = EntityState.Detached;
        await db.SaveChangesAsync();

        Assert.Equal(before, (await TrailAsync(held.Id)).Count);
    }

    private async Task<(HttpClient Patient, SlotItem Slot)> FreeWestSlotAsync(string email, int dayOffset)
    {
        var admin = await api.SignInAsync("admin.wst@medicalcenter.local");
        var monday = Monday(5);
        await GenerateWeekAsync(admin, monday);
        var patient = await api.SignInAsync(email);

        // Each test takes its own day of the week, so a day off in one can't cancel another's booking.
        var day = monday.AddDays(dayOffset);
        var slots = await SearchAsync(patient, $"locationId={SeedIds.WestLocation}&from={Iso(day)}&to={Iso(day)}&pageSize=1");
        return (patient, Assert.Single(slots));
    }

    private ServiceProvider SystemServices()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:MedicalCenter"] = api.OwnerConnectionString })
            .Build();
        return new ServiceCollection()
            .AddLogging()
            .AddSingleton<ICurrentUser, SystemCurrentUser>()
            .AddInfrastructure(configuration)
            .BuildServiceProvider();
    }

    private static async Task<Me> MeAsync(HttpClient client) => (await client.GetFromJsonAsync<Me>("/auth/me"))!;

    private async Task<List<AuditRow>> TrailAsync(Guid entityId)
    {
        await using var connection = new NpgsqlConnection(api.OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            """
            SELECT entity_type, action, actor_role, actor_user_id, location_id, changes::text, trace_id
            FROM audit_log WHERE entity_id = $1 ORDER BY occurred_at_utc, id
            """,
            connection);
        command.Parameters.Add(new NpgsqlParameter { Value = entityId });
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<AuditRow>();
        while (await reader.ReadAsync())
        {
            rows.Add(new AuditRow(
                reader.GetString(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.IsDBNull(3) ? null : reader.GetGuid(3),
                reader.GetGuid(4),
                JsonDocument.Parse(reader.GetString(5)).RootElement.Clone(),
                reader.IsDBNull(6) ? null : reader.GetString(6)));
        }

        return rows;
    }

    private static void AssertChange(AuditRow row, string property, string? from, string? to)
    {
        var change = row.Changes.GetProperty(property);
        Assert.Equal(from, change.GetProperty("from").GetString());
        Assert.Equal(to, change.GetProperty("to").GetString());
    }

    private static async Task AssertRefusedAsync(NpgsqlConnection connection, string sql, params object[] parameters)
    {
        await ExecuteAsync(connection, "SAVEPOINT attempt");
        var refused = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(connection, sql, parameters));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
        await ExecuteAsync(connection, "ROLLBACK TO SAVEPOINT attempt");
    }

    private static async Task<int> ExecuteAsync(NpgsqlConnection connection, string sql, params object[] parameters)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var value in parameters)
        {
            command.Parameters.Add(new NpgsqlParameter { Value = value });
        }

        return await command.ExecuteNonQueryAsync();
    }

    private sealed record Me(Guid? UserId, string? Role, Guid? PatientId);

    private sealed record AuditRow(
        string EntityType,
        string Action,
        string ActorRole,
        Guid? ActorUserId,
        Guid LocationId,
        JsonElement Changes,
        string? TraceId);
}
