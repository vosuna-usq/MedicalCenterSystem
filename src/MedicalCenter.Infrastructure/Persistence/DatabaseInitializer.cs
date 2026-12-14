using MedicalCenter.Infrastructure.Persistence.Seed;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

using Npgsql;

namespace MedicalCenter.Infrastructure.Persistence;

/// <summary>
/// Prepares the database (ADR-0006). Must run with the owner role. Every step is idempotent, so running it
/// again on an up-to-date database changes nothing.
/// </summary>
public sealed partial class DatabaseInitializer(
    MedicalCenterDbContext db,
    IConfiguration configuration,
    ILogger<DatabaseInitializer> logger)
{
    public const string AppRole = "app_user";

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        await EnsureAppRoleAsync(cancellationToken).ConfigureAwait(false);

        LogMigrating(logger);
        await db.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);

        if (configuration.GetValue("Seed:Enabled", defaultValue: false))
        {
            var password = configuration["Seed:DefaultPassword"];
            if (string.IsNullOrWhiteSpace(password))
            {
                throw new InvalidOperationException("Seed:DefaultPassword must be configured when seeding is enabled.");
            }

            await new DataSeeder(db, logger).SeedAsync(password, cancellationToken).ConfigureAwait(false);
        }

        LogDone(logger);
    }

    /// <summary>
    /// Creates or updates the login role the API uses. It is not a superuser, does not own the tables and
    /// cannot bypass RLS. The password comes from configuration, never from the repository.
    /// </summary>
    private async Task EnsureAppRoleAsync(CancellationToken cancellationToken)
    {
        var password = configuration["Database:AppUserPassword"];
        if (string.IsNullOrWhiteSpace(password))
        {
            throw new InvalidOperationException("Database:AppUserPassword is not configured.");
        }

        // Role DDL cannot take bind parameters; the value is a trusted config secret, quoted as a SQL literal.
        var literal = "'" + password.Replace("'", "''", StringComparison.Ordinal) + "'";
        var sql = $"""
            DO $$ BEGIN
              IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = '{AppRole}') THEN CREATE ROLE {AppRole}; END IF;
            END $$;
            ALTER ROLE {AppRole} WITH LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOBYPASSRLS PASSWORD {literal};
            """;

        var connection = (NpgsqlConnection)db.Database.GetDbConnection();
        await db.Database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await using var command = new NpgsqlCommand(sql, connection);
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            await db.Database.CloseConnectionAsync().ConfigureAwait(false);
        }

        LogRoleReady(logger, AppRole);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Database role {Role} is ready")]
    private static partial void LogRoleReady(ILogger logger, string role);

    [LoggerMessage(Level = LogLevel.Information, Message = "Applying database migrations")]
    private static partial void LogMigrating(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "Database initialization finished")]
    private static partial void LogDone(ILogger logger);
}
