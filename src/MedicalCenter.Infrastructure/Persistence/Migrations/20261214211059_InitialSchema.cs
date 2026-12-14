using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedicalCenter.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "locations",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    address = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    time_zone = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_locations", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "patients",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    first_name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    last_name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                    phone = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    medical_id = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_patients", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "specialties",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_specialties", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "doctors",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    location_id = table.Column<Guid>(type: "uuid", nullable: false),
                    specialty_id = table.Column<Guid>(type: "uuid", nullable: false),
                    first_name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    last_name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    shift = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    working_days = table.Column<int>(type: "integer", nullable: false),
                    covers_sunday_emergencies = table.Column<bool>(type: "boolean", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_doctors", x => x.id);
                    table.UniqueConstraint("ak_doctors_id_location_id", x => new { x.id, x.location_id });
                    table.ForeignKey(
                        name: "fk_doctors_locations_location_id",
                        column: x => x.location_id,
                        principalTable: "locations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_doctors_specialties_specialty_id",
                        column: x => x.specialty_id,
                        principalTable: "specialties",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "days_off",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    location_id = table.Column<Guid>(type: "uuid", nullable: false),
                    doctor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    date = table.Column<DateOnly>(type: "date", nullable: false),
                    reason = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: true),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_days_off", x => x.id);
                    table.ForeignKey(
                        name: "fk_days_off_doctors_doctor_id_location_id",
                        columns: x => new { x.doctor_id, x.location_id },
                        principalTable: "doctors",
                        principalColumns: new[] { "id", "location_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_days_off_locations_location_id",
                        column: x => x.location_id,
                        principalTable: "locations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "slots",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    location_id = table.Column<Guid>(type: "uuid", nullable: false),
                    doctor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    starts_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ends_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    local_date = table.Column<DateOnly>(type: "date", nullable: false),
                    is_bookable = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_slots", x => x.id);
                    table.UniqueConstraint("ak_slots_id_location_id_doctor_id_starts_at_utc", x => new { x.id, x.location_id, x.doctor_id, x.starts_at_utc });
                    table.ForeignKey(
                        name: "fk_slots_doctors_doctor_id_location_id",
                        columns: x => new { x.doctor_id, x.location_id },
                        principalTable: "doctors",
                        principalColumns: new[] { "id", "location_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_slots_locations_location_id",
                        column: x => x.location_id,
                        principalTable: "locations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "users",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                    role = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    location_id = table.Column<Guid>(type: "uuid", nullable: true),
                    doctor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    patient_id = table.Column<Guid>(type: "uuid", nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_users", x => x.id);
                    table.CheckConstraint("ck_users_role_shape", "(role = 'Patient' AND patient_id IS NOT NULL AND location_id IS NULL AND doctor_id IS NULL)\r\nOR (role = 'Doctor' AND doctor_id IS NOT NULL AND location_id IS NOT NULL AND patient_id IS NULL)\r\nOR (role = 'Administrator' AND location_id IS NOT NULL AND doctor_id IS NULL AND patient_id IS NULL)");
                    table.ForeignKey(
                        name: "fk_users_doctors_doctor_id_location_id",
                        columns: x => new { x.doctor_id, x.location_id },
                        principalTable: "doctors",
                        principalColumns: new[] { "id", "location_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_users_locations_location_id",
                        column: x => x.location_id,
                        principalTable: "locations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_users_patients_patient_id",
                        column: x => x.patient_id,
                        principalTable: "patients",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "appointments",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    location_id = table.Column<Guid>(type: "uuid", nullable: false),
                    slot_id = table.Column<Guid>(type: "uuid", nullable: false),
                    doctor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    patient_id = table.Column<Guid>(type: "uuid", nullable: false),
                    starts_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    hold_expires_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    confirmed_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    cancelled_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    cancelled_by = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    completed_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    status_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    eligibility_attempts = table.Column<int>(type: "integer", nullable: false),
                    last_eligibility_attempt_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_appointments", x => x.id);
                    table.ForeignKey(
                        name: "fk_appointments_locations_location_id",
                        column: x => x.location_id,
                        principalTable: "locations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_appointments_patients_patient_id",
                        column: x => x.patient_id,
                        principalTable: "patients",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_appointments_slot_consistency",
                        columns: x => new { x.slot_id, x.location_id, x.doctor_id, x.starts_at_utc },
                        principalTable: "slots",
                        principalColumns: new[] { "id", "location_id", "doctor_id", "starts_at_utc" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "user_credentials",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    password_hash = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_user_credentials", x => x.user_id);
                    table.ForeignKey(
                        name: "fk_user_credentials_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_appointments_doctor_id_starts_at_utc",
                table: "appointments",
                columns: new[] { "doctor_id", "starts_at_utc" });

            migrationBuilder.CreateIndex(
                name: "ix_appointments_location_id_starts_at_utc",
                table: "appointments",
                columns: new[] { "location_id", "starts_at_utc" });

            migrationBuilder.CreateIndex(
                name: "ix_appointments_patient_id_starts_at_utc",
                table: "appointments",
                columns: new[] { "patient_id", "starts_at_utc" });

            migrationBuilder.CreateIndex(
                name: "ix_appointments_pending_hold_expiry",
                table: "appointments",
                column: "hold_expires_at_utc",
                filter: "status = 'PendingEligibility'");

            migrationBuilder.CreateIndex(
                name: "ix_appointments_slot_id_location_id_doctor_id_starts_at_utc",
                table: "appointments",
                columns: new[] { "slot_id", "location_id", "doctor_id", "starts_at_utc" });

            migrationBuilder.CreateIndex(
                name: "ux_appointments_active_slot",
                table: "appointments",
                column: "slot_id",
                unique: true,
                filter: "status IN ('Confirmed', 'PendingEligibility')");

            migrationBuilder.CreateIndex(
                name: "ix_days_off_doctor_id_date",
                table: "days_off",
                columns: new[] { "doctor_id", "date" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_days_off_doctor_id_location_id",
                table: "days_off",
                columns: new[] { "doctor_id", "location_id" });

            migrationBuilder.CreateIndex(
                name: "ix_days_off_location_id_date",
                table: "days_off",
                columns: new[] { "location_id", "date" });

            migrationBuilder.CreateIndex(
                name: "ix_doctors_location_id_specialty_id",
                table: "doctors",
                columns: new[] { "location_id", "specialty_id" });

            migrationBuilder.CreateIndex(
                name: "ix_doctors_specialty_id",
                table: "doctors",
                column: "specialty_id");

            migrationBuilder.CreateIndex(
                name: "ix_locations_code",
                table: "locations",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_patients_medical_id",
                table: "patients",
                column: "medical_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_slots_doctor_id_local_date",
                table: "slots",
                columns: new[] { "doctor_id", "local_date" });

            migrationBuilder.CreateIndex(
                name: "ix_slots_doctor_id_location_id",
                table: "slots",
                columns: new[] { "doctor_id", "location_id" });

            migrationBuilder.CreateIndex(
                name: "ix_slots_doctor_id_starts_at_utc",
                table: "slots",
                columns: new[] { "doctor_id", "starts_at_utc" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_slots_location_id_starts_at_utc",
                table: "slots",
                columns: new[] { "location_id", "starts_at_utc" });

            migrationBuilder.CreateIndex(
                name: "ix_specialties_name",
                table: "specialties",
                column: "name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_users_doctor_id",
                table: "users",
                column: "doctor_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_users_doctor_id_location_id",
                table: "users",
                columns: new[] { "doctor_id", "location_id" });

            migrationBuilder.CreateIndex(
                name: "ix_users_email",
                table: "users",
                column: "email",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_users_location_id",
                table: "users",
                column: "location_id");

            migrationBuilder.CreateIndex(
                name: "ix_users_patient_id",
                table: "users",
                column: "patient_id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "appointments");

            migrationBuilder.DropTable(
                name: "days_off");

            migrationBuilder.DropTable(
                name: "user_credentials");

            migrationBuilder.DropTable(
                name: "slots");

            migrationBuilder.DropTable(
                name: "users");

            migrationBuilder.DropTable(
                name: "doctors");

            migrationBuilder.DropTable(
                name: "patients");

            migrationBuilder.DropTable(
                name: "locations");

            migrationBuilder.DropTable(
                name: "specialties");
        }
    }
}
