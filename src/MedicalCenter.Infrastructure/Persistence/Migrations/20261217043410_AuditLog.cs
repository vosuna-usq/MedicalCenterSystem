using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedicalCenter.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// OI-28: an append-only audit trail of changes to doctors, days off and appointments, written by
    /// AuditSaveChangesInterceptor in the same transaction as the change. Grants, RLS and the trigger are hand-written
    /// (see RowLevelSecurity):
    /// - app_user may only INSERT: it can't read the trail, nor change or delete a row.
    /// - The insert policy pins the row to the session: inside its location scope, and with the actor the connection
    ///   interceptor set (app.role, app.user_id), so an application bug can't record a change under someone else's name.
    /// - A trigger refuses UPDATE, DELETE and TRUNCATE for every role, the owner included; removing it takes a
    ///   deliberate DDL change.
    /// </summary>
    public partial class AuditLog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "audit_log",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    location_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    actor_role = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    entity_type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    entity_id = table.Column<Guid>(type: "uuid", nullable: false),
                    action = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    changes = table.Column<string>(type: "jsonb", nullable: false),
                    trace_id = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_audit_log", x => x.id);
                    table.ForeignKey(
                        name: "fk_audit_log_locations_location_id",
                        column: x => x.location_id,
                        principalTable: "locations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_audit_log_users_actor_user_id",
                        column: x => x.actor_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_audit_log_actor_user_id",
                table: "audit_log",
                column: "actor_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_audit_log_entity_type_entity_id_occurred_at_utc",
                table: "audit_log",
                columns: new[] { "entity_type", "entity_id", "occurred_at_utc" });

            migrationBuilder.CreateIndex(
                name: "ix_audit_log_location_id_occurred_at_utc",
                table: "audit_log",
                columns: new[] { "location_id", "occurred_at_utc" });

            migrationBuilder.Sql("""
                GRANT INSERT ON audit_log TO app_user;
                ALTER TABLE audit_log ENABLE ROW LEVEL SECURITY;
                CREATE POLICY insert_own_actions ON audit_log FOR INSERT TO app_user
                  WITH CHECK (
                    (app_scope_is_all() OR location_id = app_scope_location())
                    AND actor_role = app_role()
                    AND actor_user_id IS NOT DISTINCT FROM app_user_id());

                CREATE FUNCTION audit_log_append_only() RETURNS trigger
                  LANGUAGE plpgsql AS $$
                  BEGIN
                    RAISE EXCEPTION 'audit_log is append-only: % is not allowed', TG_OP
                      USING ERRCODE = 'insufficient_privilege';
                  END $$;
                CREATE TRIGGER audit_log_no_update_or_delete BEFORE UPDATE OR DELETE ON audit_log
                  FOR EACH ROW EXECUTE FUNCTION audit_log_append_only();
                CREATE TRIGGER audit_log_no_truncate BEFORE TRUNCATE ON audit_log
                  FOR EACH STATEMENT EXECUTE FUNCTION audit_log_append_only();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "audit_log");

            migrationBuilder.Sql("DROP FUNCTION IF EXISTS audit_log_append_only();");
        }
    }
}
