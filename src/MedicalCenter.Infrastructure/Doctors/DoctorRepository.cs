using MedicalCenter.Application.Doctors;
using MedicalCenter.Domain.Doctors;
using MedicalCenter.Domain.Locations;
using MedicalCenter.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace MedicalCenter.Infrastructure.Doctors;

/// <summary>EF Core queries for doctors; the location query filter limits every read to the caller's scope.</summary>
internal sealed class DoctorRepository(MedicalCenterDbContext db) : IDoctorRepository
{
    public async Task<IReadOnlyList<Specialty>> ListSpecialtiesAsync(CancellationToken cancellationToken) =>
        await db.Specialties.AsNoTracking().OrderBy(s => s.Name).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<bool> SpecialtyExistsAsync(Guid specialtyId, CancellationToken cancellationToken) =>
        db.Specialties.AnyAsync(s => s.Id == specialtyId, cancellationToken);

    public async Task<IReadOnlyList<Location>> ListLocationsAsync(CancellationToken cancellationToken) =>
        await db.Locations.AsNoTracking().OrderBy(l => l.Name).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Doctor>> ListAsync(CancellationToken cancellationToken) =>
        await db.Doctors.AsNoTracking()
            .OrderBy(d => d.LastName).ThenBy(d => d.FirstName).ThenBy(d => d.Id)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<Doctor?> FindAsync(Guid doctorId, CancellationToken cancellationToken) =>
        db.Doctors.FirstOrDefaultAsync(d => d.Id == doctorId, cancellationToken);

    public async Task<bool> TrySaveScheduleChangeAsync(Doctor doctor, DateTimeOffset afterUtc, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(doctor);

        var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            // The lock a day off takes (ADR-0003 item 4): a generation in progress finishes first, and the next one
            // waits for this commit, then reads the new schedule.
            await db.Database.ExecuteSqlAsync(
                $"SELECT 1 FROM doctors WHERE id = {doctor.Id} FOR NO KEY UPDATE",
                cancellationToken).ConfigureAwait(false);

            // A new statement after the lock, so it sees slots a generation committed while we waited.
            if (await db.Slots.AnyAsync(s => s.DoctorId == doctor.Id && s.StartsAtUtc > afterUtc, cancellationToken)
                .ConfigureAwait(false))
            {
                return false;
            }

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
    }

    public void Add(Doctor doctor) => db.Doctors.Add(doctor);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}
