using MedicalCenter.Domain.Doctors;
using MedicalCenter.Domain.Locations;
using MedicalCenter.Domain.Patients;
using MedicalCenter.Domain.Users;

using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MedicalCenter.Infrastructure.Persistence.Seed;

/// <summary>
/// Seeds 3 locations, a shared specialty catalogue, doctors, patients and one account per person.
/// Deterministic (same data every run) and idempotent (skips if locations exist).
/// Account e-mails: <c>admin.{code}@medicalcenter.local</c>, <c>doctor{nn}.{code}@medicalcenter.local</c>,
/// <c>patient{nnn}@medicalcenter.local</c>, all with the configured seed password.
/// Every 10th patient has a medical ID ending in "X", which the eligibility simulator answers as not eligible.
/// </summary>
internal sealed partial class DataSeeder(MedicalCenterDbContext db, ILogger logger)
{
    public const string EmailDomain = "medicalcenter.local";
    private const int PatientCount = 60;

    private static readonly (Guid Id, string Code, string Name, string Address, string TimeZone, int Doctors)[] Locations =
    [
        (SeedIds.CentralLocation, "cen", "Medical Center - Central", "Av. Reforma 100, Mexico City", "America/Mexico_City", 20),
        (SeedIds.NorthLocation, "nte", "Medical Center - North", "Av. Constitucion 250, Monterrey", "America/Monterrey", 12),
        (SeedIds.WestLocation, "wst", "Medical Center - West Coast", "Blvd. Agua Caliente 800, Tijuana", "America/Tijuana", 12),
    ];

    private static readonly (Guid Id, string Name)[] Specialties =
    [
        (SeedIds.Cardiology, "Cardiology"),
        (SeedIds.Dermatology, "Dermatology"),
        (SeedIds.Pediatrics, "Pediatrics"),
        (SeedIds.GeneralMedicine, "General Medicine"),
        (SeedIds.Orthopedics, "Orthopedics"),
        (SeedIds.Gynecology, "Gynecology"),
    ];

    private static readonly string[] FirstNames =
    [
        "Ana", "Luis", "Maria", "Carlos", "Sofia", "Jorge", "Lucia", "Miguel", "Elena", "Diego",
        "Valeria", "Pedro", "Camila", "Andres", "Paula", "Ricardo", "Daniela", "Fernando", "Gabriela", "Javier",
    ];

    private static readonly string[] LastNames =
    [
        "Garcia", "Martinez", "Lopez", "Hernandez", "Gonzalez", "Perez", "Rodriguez", "Sanchez", "Ramirez", "Torres",
        "Flores", "Rivera", "Gomez", "Diaz", "Reyes", "Morales", "Cruz", "Ortiz", "Gutierrez", "Chavez",
    ];

    private static readonly WorkingDays[] WorkingDayPatterns =
    [
        WorkingDays.MondayToFriday,
        WorkingDays.MondayToSaturday,
        WorkingDays.Monday | WorkingDays.Wednesday | WorkingDays.Friday,
        WorkingDays.Tuesday | WorkingDays.Thursday | WorkingDays.Saturday,
    ];

    public async Task SeedAsync(string defaultPassword, CancellationToken cancellationToken)
    {
        if (await db.Locations.AnyAsync(cancellationToken).ConfigureAwait(false))
        {
            LogSkipped(logger);
            return;
        }

        // One hash reused for every seeded account keeps seeding fast; real accounts each get their own salt.
        var passwordHash = new PasswordHasher<User>().HashPassword(null!, defaultPassword);

        db.Specialties.AddRange(Specialties.Select(s => new Specialty(s.Id, s.Name)));

        var doctorCount = 0;
        foreach (var location in Locations)
        {
            db.Locations.Add(new Location(location.Id, location.Code.ToUpperInvariant(), location.Name, location.Address, location.TimeZone));
            AddAccount(User.ForAdministrator($"admin.{location.Code}@{EmailDomain}", location.Id), passwordHash);

            for (var i = 0; i < location.Doctors; i++, doctorCount++)
            {
                var doctor = new Doctor(
                    locationId: location.Id,
                    specialtyId: Specialties[i % Specialties.Length].Id,
                    firstName: FirstNames[(doctorCount * 7) % FirstNames.Length],
                    lastName: LastNames[(doctorCount * 3) % LastNames.Length],
                    shift: i % 2 == 0 ? Shift.Morning : Shift.Afternoon,
                    workingDays: WorkingDayPatterns[i % WorkingDayPatterns.Length],
                    coversSundayEmergencies: i % 5 == 0);
                db.Doctors.Add(doctor);
                AddAccount(User.ForDoctor($"doctor{i + 1:00}.{location.Code}@{EmailDomain}", location.Id, doctor.Id), passwordHash);
            }
        }

        for (var i = 1; i <= PatientCount; i++)
        {
            var medicalId = i % 10 == 0 ? $"MC-{i:000000}X" : $"MC-{i:000000}";
            var patient = new Patient(
                firstName: FirstNames[(i * 11) % FirstNames.Length],
                lastName: LastNames[(i * 13) % LastNames.Length],
                email: $"patient{i:000}@{EmailDomain}",
                phone: $"+52 55 5000 {i:0000}",
                medicalId: medicalId);
            db.Patients.Add(patient);
            AddAccount(User.ForPatient(patient.Email, patient.Id), passwordHash);
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        LogSeeded(logger, Locations.Length, doctorCount, PatientCount);
    }

    private void AddAccount(User user, string passwordHash)
    {
        db.Users.Add(user);
        db.UserCredentials.Add(new UserCredential(user.Id, passwordHash));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Seed data already present; skipping")]
    private static partial void LogSkipped(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "Seeded {Locations} locations, {Doctors} doctors and {Patients} patients")]
    private static partial void LogSeeded(ILogger logger, int locations, int doctors, int patients);
}
