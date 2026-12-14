using System.Data.Common;

using MedicalCenter.Application.Abstractions;

using Microsoft.EntityFrameworkCore.Diagnostics;

namespace MedicalCenter.Infrastructure.Persistence.Interceptors;

/// <summary>
/// ADR-0002, layer 2: on every connection open, tells Postgres who the caller is. Row-level security policies read
/// these settings; missing or empty values grant nothing (fail closed). Npgsql resets session state when a
/// connection returns to the pool, and we set it on every open anyway.
/// </summary>
internal sealed class LocationScopeConnectionInterceptor : DbConnectionInterceptor
{
    private const string Sql = """
        SELECT set_config('app.location_scope', @scope, false),
               set_config('app.role', @role, false),
               set_config('app.user_id', @user_id, false),
               set_config('app.patient_id', @patient_id, false)
        """;

    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        using var command = CreateCommand(connection, eventData);
        command.ExecuteNonQuery();
    }

    public override async Task ConnectionOpenedAsync(
        DbConnection connection,
        ConnectionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        await using var command = CreateCommand(connection, eventData);
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static DbCommand CreateCommand(DbConnection connection, ConnectionEndEventData eventData)
    {
        var user = (eventData.Context as MedicalCenterDbContext)?.CurrentUser;

        var command = connection.CreateCommand();
        command.CommandText = Sql;
        AddParameter(command, "scope", user?.LocationScope.ToDatabaseSetting() ?? string.Empty);
        AddParameter(command, "role", RoleSetting(user));
        AddParameter(command, "user_id", user?.UserId?.ToString() ?? string.Empty);
        AddParameter(command, "patient_id", user?.PatientId?.ToString() ?? string.Empty);
        return command;
    }

    private static string RoleSetting(ICurrentUser? user) => user switch
    {
        null => string.Empty,
        { IsSystem: true } => "System",
        _ => user.Role?.ToString() ?? string.Empty,
    };

    private static void AddParameter(DbCommand command, string name, string value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }
}
