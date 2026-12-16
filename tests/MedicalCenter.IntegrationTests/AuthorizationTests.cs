using System.Net;
using System.Net.Http.Json;

using MedicalCenter.Infrastructure.Persistence.Seed;

using Npgsql;

using static MedicalCenter.IntegrationTests.TestApi;

namespace MedicalCenter.IntegrationTests;

/// <summary>ADR-0002 and BR-08: who can see and change which appointments, through the API and in the database.</summary>
[Collection(SharedApi.Name)]
public sealed class AuthorizationTests(ApiFactory api)
{
    [Fact]
    public async Task A_patient_cannot_read_or_cancel_another_patients_appointment_OI06()
    {
        var (owner, booked) = await BookAtCentralAsync("patient020@medicalcenter.local");
        var other = await api.SignInAsync("patient021@medicalcenter.local");

        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/appointments/{booked.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsync($"/appointments/{booked.Id}/cancel", null)).StatusCode);
        var mine = await other.GetFromJsonAsync<Page<AppointmentItem>>("/appointments/mine?pageSize=100");
        Assert.DoesNotContain(mine!.Items, a => a.Id == booked.Id);

        // The owner still sees it, untouched.
        var own = await owner.GetFromJsonAsync<AppointmentItem>($"/appointments/{booked.Id}");
        Assert.Equal("PendingEligibility", own!.Status);
    }

    [Fact]
    public async Task An_administrator_of_another_location_cannot_read_or_complete_the_appointment()
    {
        var (_, booked) = await BookAtCentralAsync("patient022@medicalcenter.local");
        var north = await api.SignInAsync("admin.nte@medicalcenter.local");
        var monday = Monday(1);

        var list = await north.GetFromJsonAsync<Page<AppointmentItem>>(
            $"/admin/appointments?from={Iso(monday)}&to={Iso(monday.AddDays(6))}&pageSize=100");
        Assert.DoesNotContain(list!.Items, a => a.Id == booked.Id);
        Assert.Equal(HttpStatusCode.NotFound, (await north.PostAsync($"/admin/appointments/{booked.Id}/complete", null)).StatusCode);

        var central = await api.SignInAsync("admin.cen@medicalcenter.local");
        var centralList = await central.GetFromJsonAsync<Page<AppointmentItem>>(
            $"/admin/appointments?from={Iso(monday)}&to={Iso(monday.AddDays(6))}&pageSize=100&doctorId={booked.DoctorId}");
        Assert.Contains(centralList!.Items, a => a.Id == booked.Id);
    }

    [Fact]
    public async Task Patients_and_doctors_cannot_use_administrator_routes()
    {
        var patient = await api.SignInAsync("patient023@medicalcenter.local");
        var doctor = await api.SignInAsync("doctor01.cen@medicalcenter.local");

        Assert.Equal(HttpStatusCode.Forbidden, (await patient.GetAsync("/admin/appointments")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await doctor.GetAsync("/admin/appointments")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await doctor.GetAsync("/slots")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await patient.GetAsync("/doctor/schedule")).StatusCode);
    }

    /// <summary>
    /// RLS on its own, without the application: a session scoped to the North location, connected as app_user,
    /// sees nothing of Central's appointment, can't update it, and can't write a Central row.
    /// </summary>
    [Fact]
    public async Task Row_level_security_alone_keeps_a_location_out_of_another_locations_rows()
    {
        var (_, booked) = await BookAtCentralAsync("patient024@medicalcenter.local");

        await using var connection = new NpgsqlConnection(api.AppUserConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await ExecuteAsync(
            connection,
            "SELECT set_config('app.location_scope', $1, true), set_config('app.role', 'Administrator', true)",
            SeedIds.NorthLocation.ToString());

        Assert.Equal(0L, await ScalarAsync<long>(connection, "SELECT count(*) FROM appointments WHERE id = $1", booked.Id));
        Assert.Equal(0, await ExecuteAsync(
            connection, "UPDATE appointments SET status = 'Completed' WHERE id = $1", booked.Id));

        await ExecuteAsync(connection, "SAVEPOINT before_insert");
        var refused = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(
            connection,
            "INSERT INTO days_off (id, location_id, doctor_id, date, created_at_utc) VALUES (gen_random_uuid(), $1, $2, $3, now())",
            booked.LocationId, booked.DoctorId, Monday(3)));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
        await ExecuteAsync(connection, "ROLLBACK TO SAVEPOINT before_insert");

        // The same session scoped to Central does see it: the policy, not a missing row, hid it.
        await ExecuteAsync(connection, "SELECT set_config('app.location_scope', $1, true)", SeedIds.CentralLocation.ToString());
        Assert.Equal(1L, await ScalarAsync<long>(connection, "SELECT count(*) FROM appointments WHERE id = $1", booked.Id));
    }

    private async Task<(HttpClient Patient, AppointmentItem Appointment)> BookAtCentralAsync(string email)
    {
        var admin = await api.SignInAsync("admin.cen@medicalcenter.local");
        var monday = Monday(1);
        await GenerateWeekAsync(admin, monday);
        var patient = await api.SignInAsync(email);

        // Other tests book in this week too: take a free slot and retry if someone wins it first.
        foreach (var slot in await SearchAsync(
            patient, $"locationId={SeedIds.CentralLocation}&from={Iso(monday.AddDays(3))}&to={Iso(monday.AddDays(5))}&pageSize=20"))
        {
            var response = await BookAsync(patient, slot.SlotId);
            if (response.StatusCode == HttpStatusCode.Accepted)
            {
                return (patient, (await response.Content.ReadFromJsonAsync<AppointmentItem>())!);
            }
        }

        throw new InvalidOperationException("No free slot to book.");
    }

    private static async Task<int> ExecuteAsync(NpgsqlConnection connection, string sql, params object[] parameters)
    {
        await using var command = Command(connection, sql, parameters);
        return await command.ExecuteNonQueryAsync();
    }

    private static async Task<T> ScalarAsync<T>(NpgsqlConnection connection, string sql, params object[] parameters)
    {
        await using var command = Command(connection, sql, parameters);
        return (T)(await command.ExecuteScalarAsync())!;
    }

    private static NpgsqlCommand Command(NpgsqlConnection connection, string sql, object[] parameters)
    {
        var command = new NpgsqlCommand(sql, connection);
        foreach (var value in parameters)
        {
            command.Parameters.Add(new NpgsqlParameter { Value = value });
        }

        return command;
    }
}
