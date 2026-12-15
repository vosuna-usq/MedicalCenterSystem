using System.Data.Common;

using MedicalCenter.Application.Authentication;
using MedicalCenter.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace MedicalCenter.Infrastructure.Authentication;

/// <summary>
/// Calls <c>app_login_lookup</c> (ADR-0005). app_user has no grant on <c>user_credentials</c>; this
/// SECURITY DEFINER function returns at most one hash, for one e-mail, so no query can list them all.
/// </summary>
internal sealed class LoginLookup(MedicalCenterDbContext context) : ILoginLookup
{
    private const string Sql = """
        SELECT user_id, password_hash, role, location_id, doctor_id, patient_id, is_active
        FROM app_login_lookup(@email)
        """;

    public async Task<LoginAccount?> FindByEmailAsync(string email, CancellationToken cancellationToken)
    {
        // Opening through EF runs the scoping interceptor, so the session settings are those of an anonymous caller.
        await context.Database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await using var command = context.Database.GetDbConnection().CreateCommand();
            command.CommandText = Sql;
            var parameter = command.CreateParameter();
            parameter.ParameterName = "email";
            parameter.Value = email;
            command.Parameters.Add(parameter);

            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                return null;
            }

            return new LoginAccount(
                reader.GetGuid(0),
                reader.GetString(1),
                reader.GetString(2),
                NullableGuid(reader, 3),
                NullableGuid(reader, 4),
                NullableGuid(reader, 5),
                reader.GetBoolean(6));
        }
        finally
        {
            await context.Database.CloseConnectionAsync().ConfigureAwait(false);
        }
    }

    private static Guid? NullableGuid(DbDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : reader.GetGuid(ordinal);
}
