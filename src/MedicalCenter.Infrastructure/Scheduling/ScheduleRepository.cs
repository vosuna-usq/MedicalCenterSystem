using MedicalCenter.Application.Common;
using MedicalCenter.Application.Scheduling;
using MedicalCenter.Domain.Appointments;
using MedicalCenter.Domain.Doctors;
using MedicalCenter.Domain.Locations;
using MedicalCenter.Domain.Notifications;
using MedicalCenter.Domain.Scheduling;
using MedicalCenter.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

using Npgsql;

namespace MedicalCenter.Infrastructure.Scheduling;

/// <summary>
/// Slots and days off. The raw SQL here skips EF's save interceptor, so it only touches doctors the caller could
/// already read through the location filter; Postgres RLS checks every row it writes anyway (ADR-0002).
/// <para>
/// Generation, days off and schedule changes for the same doctor are serialized on the doctor row: generation
/// takes <c>FOR SHARE</c> (generations don't block each other), a day off or schedule change takes
/// <c>FOR NO KEY UPDATE</c> (it waits for them, and they wait for it). Without that, a generation that read
/// "no day off" or the old shift could insert bookable slots the other change was meant to prevent.
/// </para>
/// </summary>
internal sealed class ScheduleRepository(MedicalCenterDbContext db) : IScheduleRepository
{
    private static readonly AppointmentStatus[] HoldingStatuses = [.. AppointmentStatuses.HoldingSlot];

    public Task<Location?> FindLocationAsync(Guid locationId, CancellationToken cancellationToken) =>
        db.Locations.AsNoTracking().FirstOrDefaultAsync(l => l.Id == locationId, cancellationToken);

    public async Task<SlotGenerationOutcome> GenerateSlotsAsync(
        Guid locationId,
        Func<IReadOnlyList<Doctor>, IReadOnlyCollection<Slot>> plan,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plan);

        var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            // Read under FOR SHARE: if a schedule change or day off holds a doctor row, Postgres waits for it and
            // returns the committed version, so we never plan from a schedule that is about to change. Ordered by id
            // so concurrent generations lock and insert in the same order instead of deadlocking.
            var doctors = await db.Doctors
                .FromSql($"SELECT * FROM doctors WHERE location_id = {locationId} AND is_active ORDER BY id FOR SHARE")
                .AsNoTracking()
                .ToListAsync(cancellationToken).ConfigureAwait(false);

            var slots = plan(doctors);
            var inserted = await InsertAsync(slots, cancellationToken).ConfigureAwait(false);

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return new SlotGenerationOutcome(doctors.Count, slots.Count, inserted);
        }
    }

    // A separate statement from the lock, so under read committed it sees any day off committed while we waited.
    // ON CONFLICT DO NOTHING on (doctor_id, starts_at_utc) makes re-running a week a no-op (ADR-0007).
    private async Task<int> InsertAsync(IReadOnlyCollection<Slot> slots, CancellationToken cancellationToken)
    {
        if (slots.Count == 0)
        {
            return 0;
        }

        var ids = slots.Select(s => s.Id).ToArray();
        var locationIds = slots.Select(s => s.LocationId).ToArray();
        var doctorIds = slots.Select(s => s.DoctorId).ToArray();
        var starts = slots.Select(s => s.StartsAtUtc).ToArray();
        var ends = slots.Select(s => s.EndsAtUtc).ToArray();
        var localDates = slots.Select(s => s.LocalDate).ToArray();

        return await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO slots (id, location_id, doctor_id, starts_at_utc, ends_at_utc, local_date, is_bookable)
            SELECT s.id, s.location_id, s.doctor_id, s.starts_at_utc, s.ends_at_utc, s.local_date,
                   NOT EXISTS (SELECT 1 FROM days_off d WHERE d.doctor_id = s.doctor_id AND d.date = s.local_date)
            FROM unnest({ids}, {locationIds}, {doctorIds}, {starts}, {ends}, {localDates})
                 AS s(id, location_id, doctor_id, starts_at_utc, ends_at_utc, local_date)
            ON CONFLICT (doctor_id, starts_at_utc) DO NOTHING
            """,
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<Slot>> ListSlotsAsync(
        Guid doctorId,
        DateOnly firstDate,
        DateOnly lastDate,
        CancellationToken cancellationToken) =>
        await db.Slots.AsNoTracking()
            .Where(s => s.DoctorId == doctorId && s.LocalDate >= firstDate && s.LocalDate <= lastDate)
            .OrderBy(s => s.StartsAtUtc)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<DayOff>> ListDaysOffAsync(
        Guid doctorId,
        DateOnly firstDate,
        DateOnly lastDate,
        CancellationToken cancellationToken) =>
        await db.DaysOff.AsNoTracking()
            .Where(d => d.DoctorId == doctorId && d.Date >= firstDate && d.Date <= lastDate)
            .OrderBy(d => d.Date)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<DayOffOutcome> RecordDayOffAsync(
        DayOff dayOff,
        DateTimeOffset nowUtc,
        Func<Appointment, Notification?> resolve,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dayOff);
        ArgumentNullException.ThrowIfNull(resolve);

        var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            await db.Database.ExecuteSqlAsync(
                $"SELECT 1 FROM doctors WHERE id = {dayOff.DoctorId} FOR NO KEY UPDATE",
                cancellationToken).ConfigureAwait(false);

            // Days off for this doctor are serialized by the lock above, so this check can't race; the catch below
            // is only a backstop. Checking first keeps the usual duplicate out of the error logs.
            if (await db.DaysOff.AnyAsync(d => d.DoctorId == dayOff.DoctorId && d.Date == dayOff.Date, cancellationToken)
                .ConfigureAwait(false))
            {
                throw DuplicateDayOff();
            }

            db.DaysOff.Add(dayOff);
            try
            {
                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                throw DuplicateDayOff();
            }

            // ADR-0003: the row locks wait for bookings in flight on these slots (they hold FOR SHARE), and new
            // bookings now see is_bookable = false.
            var slotsBlocked = await db.Database.ExecuteSqlAsync(
                $"""
                UPDATE slots SET is_bookable = false
                WHERE doctor_id = {dayOff.DoctorId} AND local_date = {dayOff.Date} AND is_bookable
                """,
                cancellationToken).ConfigureAwait(false);

            // A new statement, so it sees every booking that committed while the update waited. Every appointment
            // that still holds a slot that hasn't started, including pending holds that lapsed (resolve expires them).
            // FOR UPDATE: a booking whose insurer call is still running saves its eligibility outcome after its hold
            // committed; locking the rows makes that save wait for this transaction and then lose on xmin (the
            // booking answers with the clinic's cancellation), instead of this day off failing with a 409.
            // xmin is a system column (not in *), mapped as Version.
            var appointments = await db.Appointments
                .FromSql($"""
                    SELECT *, xmin FROM appointments
                    WHERE doctor_id = {dayOff.DoctorId}
                      AND starts_at_utc > {nowUtc}
                      AND slot_id IN (SELECT id FROM slots WHERE doctor_id = {dayOff.DoctorId} AND local_date = {dayOff.Date})
                    FOR UPDATE
                    """)
                .Where(a => HoldingStatuses.Contains(a.Status))
                .OrderBy(a => a.StartsAtUtc)
                .ToListAsync(cancellationToken).ConfigureAwait(false);

            foreach (var appointment in appointments)
            {
                if (resolve(appointment) is { } notification)
                {
                    db.Notifications.Add(notification);
                }
            }

            // The rows are locked, so no one else can have changed them since they were read.
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

            return new DayOffOutcome(slotsBlocked, appointments);
        }
    }

    private static ConflictException DuplicateDayOff() =>
        new("day_off.already_recorded", "This doctor already has a day off on that date.");
}
