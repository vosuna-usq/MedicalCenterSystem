using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedicalCenter.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// ADR-0002 layer 2 and ADR-0005: least-privilege grants for the API role (app_user) and row-level security.
    /// Hand-written: EF Core does not model grants, policies or functions.
    /// <list type="bullet">
    /// <item>Location-owned tables: rows visible and writable only inside the caller's location scope.</item>
    /// <item>users: own account, or the accounts of an administrator's location. Read-only for app_user.</item>
    /// <item>patients: staff, or the patient's own row (BR-08).</item>
    /// <item>user_credentials: no access at all; login reads one hash through <c>app_login_lookup</c>.</item>
    /// </list>
    /// The caller is described by session settings written by LocationScopeConnectionInterceptor. Missing, empty or
    /// malformed values grant nothing (fail closed). New tables get NO grants by default: each future migration must
    /// grant explicitly.
    /// </summary>
    public partial class RowLevelSecurity : Migration
    {
        private static readonly string[] LocationScopedTables = ["doctors", "slots", "days_off", "appointments"];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // The migrator normally creates the role (with its password) before migrating; this keeps the
            // migration self-contained when applied with `dotnet ef database update`.
            migrationBuilder.Sql("""
                DO $$ BEGIN
                  IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'app_user') THEN CREATE ROLE app_user; END IF;
                END $$;
                """);

            migrationBuilder.Sql("""
                GRANT USAGE ON SCHEMA public TO app_user;
                GRANT SELECT ON locations, specialties, users TO app_user;
                GRANT SELECT, INSERT, UPDATE ON doctors, patients, slots, appointments TO app_user;
                GRANT SELECT, INSERT, UPDATE, DELETE ON days_off TO app_user;
                -- user_credentials: deliberately no grant.
                """);

            migrationBuilder.Sql("""
                CREATE FUNCTION app_setting_uuid(setting text) RETURNS uuid
                  LANGUAGE sql STABLE AS
                  $$ SELECT CASE
                       WHEN current_setting(setting, true) ~* '^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$'
                       THEN current_setting(setting, true)::uuid
                     END $$;

                CREATE FUNCTION app_scope_is_all() RETURNS boolean
                  LANGUAGE sql STABLE AS
                  $$ SELECT coalesce(current_setting('app.location_scope', true) = 'all', false) $$;

                CREATE FUNCTION app_scope_location() RETURNS uuid
                  LANGUAGE sql STABLE AS $$ SELECT app_setting_uuid('app.location_scope') $$;

                CREATE FUNCTION app_role() RETURNS text
                  LANGUAGE sql STABLE AS $$ SELECT coalesce(current_setting('app.role', true), '') $$;

                CREATE FUNCTION app_user_id() RETURNS uuid
                  LANGUAGE sql STABLE AS $$ SELECT app_setting_uuid('app.user_id') $$;

                CREATE FUNCTION app_patient_id() RETURNS uuid
                  LANGUAGE sql STABLE AS $$ SELECT app_setting_uuid('app.patient_id') $$;
                """);

            foreach (var table in LocationScopedTables)
            {
                migrationBuilder.Sql($"""
                    ALTER TABLE {table} ENABLE ROW LEVEL SECURITY;
                    CREATE POLICY location_scope ON {table} TO app_user
                      USING (app_scope_is_all() OR location_id = app_scope_location())
                      WITH CHECK (app_scope_is_all() OR location_id = app_scope_location());
                    """);
            }

            migrationBuilder.Sql("""
                ALTER TABLE users ENABLE ROW LEVEL SECURITY;
                CREATE POLICY users_read ON users FOR SELECT TO app_user
                  USING (app_role() = 'System'
                         OR id = app_user_id()
                         OR (app_role() = 'Administrator' AND location_id = app_scope_location()));

                ALTER TABLE patients ENABLE ROW LEVEL SECURITY;
                CREATE POLICY patients_read ON patients FOR SELECT TO app_user
                  USING (app_role() IN ('System', 'Administrator', 'Doctor') OR id = app_patient_id());
                CREATE POLICY patients_insert ON patients FOR INSERT TO app_user
                  WITH CHECK (app_role() IN ('System', 'Administrator'));
                CREATE POLICY patients_update ON patients FOR UPDATE TO app_user
                  USING (app_role() IN ('System', 'Administrator') OR id = app_patient_id())
                  WITH CHECK (app_role() IN ('System', 'Administrator') OR id = app_patient_id());

                -- No policy: even if a grant is added by mistake, app_user still sees no rows.
                ALTER TABLE user_credentials ENABLE ROW LEVEL SECURITY;
                """);

            // The only way the API can read a password hash: one e-mail at a time. SECURITY DEFINER runs as the
            // owner (bypassing the deny-all above); the fixed search_path prevents object hijacking.
            migrationBuilder.Sql("""
                CREATE FUNCTION app_login_lookup(p_email text)
                  RETURNS TABLE (user_id uuid, password_hash text, role text, location_id uuid,
                                 doctor_id uuid, patient_id uuid, is_active boolean)
                  LANGUAGE sql STABLE SECURITY DEFINER SET search_path = public, pg_temp AS
                  $$ SELECT u.id, c.password_hash::text, u.role::text, u.location_id, u.doctor_id, u.patient_id, u.is_active
                     FROM users u JOIN user_credentials c ON c.user_id = u.id
                     WHERE u.email = lower(btrim(p_email)) $$;
                REVOKE ALL ON FUNCTION app_login_lookup(text) FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION app_login_lookup(text) TO app_user;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP FUNCTION IF EXISTS app_login_lookup(text);
                ALTER TABLE user_credentials DISABLE ROW LEVEL SECURITY;
                DROP POLICY IF EXISTS patients_update ON patients;
                DROP POLICY IF EXISTS patients_insert ON patients;
                DROP POLICY IF EXISTS patients_read ON patients;
                ALTER TABLE patients DISABLE ROW LEVEL SECURITY;
                DROP POLICY IF EXISTS users_read ON users;
                ALTER TABLE users DISABLE ROW LEVEL SECURITY;
                """);

            foreach (var table in LocationScopedTables)
            {
                migrationBuilder.Sql($"""
                    DROP POLICY IF EXISTS location_scope ON {table};
                    ALTER TABLE {table} DISABLE ROW LEVEL SECURITY;
                    """);
            }

            migrationBuilder.Sql("""
                DROP FUNCTION IF EXISTS app_patient_id();
                DROP FUNCTION IF EXISTS app_user_id();
                DROP FUNCTION IF EXISTS app_role();
                DROP FUNCTION IF EXISTS app_scope_location();
                DROP FUNCTION IF EXISTS app_scope_is_all();
                DROP FUNCTION IF EXISTS app_setting_uuid(text);
                REVOKE ALL ON locations, specialties, users, doctors, patients, slots, appointments, days_off FROM app_user;
                REVOKE USAGE ON SCHEMA public FROM app_user;
                """);
        }
    }
}
