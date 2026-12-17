using System.Linq.Expressions;

using MedicalCenter.Application.Appointments;
using MedicalCenter.Application.Common;
using MedicalCenter.Domain.Appointments;
using MedicalCenter.Domain.Scheduling;
using MedicalCenter.Infrastructure.Persistence;
using MedicalCenter.Infrastructure.Persistence.Configurations;

using Microsoft.EntityFrameworkCore;

using Npgsql;

namespace MedicalCenter.Infrastructure.Appointments;

internal sealed class AppointmentRepository(MedicalCenterDbContext db) : IAppointmentRepository
{
    /// <summary>
    /// <c>status = 'PendingEligibility' OR status = 'Confirmed'</c> as SQL literals, built from the domain set. Literals
    /// (not an array parameter) let Postgres match the predicate of the partial index <c>ux_appointments_active_slot</c>,
    /// so "is this slot taken?" is an index probe (ADR-0003).
    /// </summary>
    private static readonly Expression<Func<Appointment, bool>> HoldsSlot = BuildHoldsSlot();

    public async Task<IReadOnlyList<AvailableSlotRow>> SearchAvailableSlotsAsync(SlotSearchQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var (windowStart, windowEnd) = UtcWindow(query.FirstDate, query.LastDate);
        // A pending hold that already lapsed doesn't count: booking expires it and takes the slot (see HoldSlotAsync).
        var holding = db.Appointments.Where(HoldsSlot)
            .Where(a => !(a.Status == AppointmentStatus.PendingEligibility && a.HoldExpiresAtUtc <= query.AfterUtc));

        var slots = db.Slots.AsNoTracking().Where(s =>
            s.IsBookable
            && s.StartsAtUtc > query.AfterUtc
            && s.StartsAtUtc >= windowStart && s.StartsAtUtc < windowEnd
            && s.LocalDate >= query.FirstDate && s.LocalDate <= query.LastDate);
        if (query.LocationId is { } locationId)
        {
            slots = slots.Where(s => s.LocationId == locationId);
        }

        if (query.DoctorId is { } doctorId)
        {
            slots = slots.Where(s => s.DoctorId == doctorId);
        }

        var doctors = db.Doctors.AsNoTracking().Where(d => d.IsActive);
        if (query.SpecialtyId is { } specialtyId)
        {
            doctors = doctors.Where(d => d.SpecialtyId == specialtyId);
        }

        return await (
            from s in slots
            join d in doctors on s.DoctorId equals d.Id
            join sp in db.Specialties on d.SpecialtyId equals sp.Id
            join l in db.Locations on s.LocationId equals l.Id
            where !holding.Any(a => a.SlotId == s.Id)
            orderby s.StartsAtUtc, s.Id
            select new AvailableSlotRow(
                s.Id, l.Id, l.Name, l.TimeZone, d.Id, d.FirstName, d.LastName, sp.Id, sp.Name, s.StartsAtUtc, s.EndsAtUtc))
            .Skip(query.Skip)
            .Take(query.Take)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<Appointment> HoldSlotAsync(
        Guid slotId,
        DateTimeOffset nowUtc,
        Func<Slot, Appointment> hold,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(hold);

        var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            // ADR-0003: the share lock doesn't block other bookings, but a day off's UPDATE of this row waits for it,
            // and if the day off got there first we wait and read its committed row (is_bookable = false), which
            // Hold refuses. No is_bookable filter here, so that case is a clear 422 rather than a 404.
            var slot = await db.Slots
                .FromSql($"SELECT * FROM slots WHERE id = {slotId} FOR SHARE")
                .AsNoTracking()
                .SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false)
                ?? throw new NotFoundException("Slot");

            // The usual "someone took it" answer, without an insert that fails (EF logs every failed save as an
            // error). It can't replace the unique index: two requests can both pass this check.
            var current = await db.Appointments.Where(HoldsSlot)
                .FirstOrDefaultAsync(a => a.SlotId == slotId, cancellationToken).ConfigureAwait(false);
            if (current is not null)
            {
                if (!current.IsHoldExpired(nowUtc))
                {
                    throw SlotTaken();
                }

                // Lazy expiry: a pending hold that lapsed releases the slot to the next booking, so no slot stays
                // blocked even before the eligibility worker runs (ADR-0004). Two bookings racing here collide on
                // the xmin token (409) or the unique index (409).
                current.Expire(nowUtc);
                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }

            var appointment = hold(slot);
            db.Appointments.Add(appointment);
            try
            {
                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (DbUpdateException ex) when (ex.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation,
                ConstraintName: AppointmentConfiguration.ActiveSlotIndexName,
            })
            {
                // Lost the race on the partial unique index. Only that index means "slot taken"; any other unique
                // violation is a bug and stays a 500.
                db.Entry(appointment).State = EntityState.Detached;
                throw SlotTaken();
            }

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return appointment;
        }
    }

    public Task<Appointment?> FindAsync(Guid appointmentId, CancellationToken cancellationToken) =>
        db.Appointments.FirstOrDefaultAsync(a => a.Id == appointmentId, cancellationToken);

    public async Task<IReadOnlyList<AppointmentRow>> ListAsync(AppointmentQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var appointments = db.Appointments.AsNoTracking();
        if (query.Id is { } id)
        {
            appointments = appointments.Where(a => a.Id == id);
        }

        if (query.PatientId is { } patientId)
        {
            appointments = appointments.Where(a => a.PatientId == patientId);
        }

        if (query.DoctorId is { } doctorId)
        {
            appointments = appointments.Where(a => a.DoctorId == doctorId);
        }

        if (query.Statuses is { Count: > 0 } statuses)
        {
            appointments = appointments.Where(a => statuses.Contains(a.Status));
        }

        var slots = db.Slots.AsNoTracking();
        if (query.FirstDate is { } first && query.LastDate is { } last)
        {
            var (windowStart, windowEnd) = UtcWindow(first, last);
            appointments = appointments.Where(a => a.StartsAtUtc >= windowStart && a.StartsAtUtc < windowEnd);
            slots = slots.Where(s => s.LocalDate >= first && s.LocalDate <= last);
        }

        var rows =
            from a in appointments
            join s in slots on a.SlotId equals s.Id
            join d in db.Doctors on a.DoctorId equals d.Id
            join sp in db.Specialties on d.SpecialtyId equals sp.Id
            join l in db.Locations on a.LocationId equals l.Id
            join p in db.Patients on a.PatientId equals p.Id
            select new { a, s, d, sp, l, p };

        rows = query.NewestFirst
            ? rows.OrderByDescending(r => r.a.StartsAtUtc).ThenByDescending(r => r.a.Id)
            : rows.OrderBy(r => r.a.StartsAtUtc).ThenBy(r => r.a.Id);

        return await rows
            .Skip(query.Skip)
            .Take(query.Take)
            .Select(r => new AppointmentRow(
                r.a.Id,
                r.a.Status,
                r.a.SlotId,
                r.l.Id,
                r.l.Name,
                r.l.TimeZone,
                r.d.Id,
                r.d.FirstName,
                r.d.LastName,
                r.sp.Name,
                r.p.Id,
                r.p.FirstName,
                r.p.LastName,
                r.a.StartsAtUtc,
                r.s.EndsAtUtc,
                r.a.HoldExpiresAtUtc,
                r.a.CancelledBy,
                r.a.StatusReason))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);

    public async Task<bool> TrySaveTransitionAsync(Appointment appointment, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            // The worker and the booking request (or a patient's cancel) raced on the same row; the other one won.
            // EF logs this save as failed. It is rare: the worker leases rows, and leaves new holds alone for a pass.
            db.Entry(appointment).State = EntityState.Detached;
            return false;
        }
    }

    public Task<string?> FindMedicalIdAsync(Guid patientId, CancellationToken cancellationToken) =>
        db.Patients.Where(p => p.Id == patientId).Select(p => (string?)p.MedicalId).FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<Appointment>> ExpireLapsedHoldsAsync(
        DateTimeOffset nowUtc,
        int batchSize,
        CancellationToken cancellationToken)
    {
        var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            // Served by ix_appointments_pending_hold_expiry. xmin is a system column (not in *), mapped as Version.
            // SKIP LOCKED: a row another instance (or a booking of the
            // same slot) is changing right now is left to it.
            var lapsed = await db.Appointments
                .FromSql($"""
                    SELECT *, xmin FROM appointments
                    WHERE status = 'PendingEligibility' AND hold_expires_at_utc <= {nowUtc}
                    ORDER BY hold_expires_at_utc
                    LIMIT {batchSize}
                    FOR UPDATE SKIP LOCKED
                    """)
                .ToListAsync(cancellationToken).ConfigureAwait(false);

            foreach (var appointment in lapsed)
            {
                appointment.Expire(nowUtc);
            }

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return lapsed;
        }
    }

    public async Task<IReadOnlyList<PendingEligibilityCheck>> ClaimPendingChecksAsync(
        DateTimeOffset nowUtc,
        TimeSpan lease,
        int batchSize,
        CancellationToken cancellationToken)
    {
        var leasedBefore = nowUtc - lease;
        var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            // The lease: a hold is due once its last insurer call, or before any its booking (whose own call may still
            // be running), is older than one interval. The oldest go first.
            var claimed = await db.Appointments
                .FromSql($"""
                    SELECT *, xmin FROM appointments
                    WHERE status = 'PendingEligibility'
                      AND hold_expires_at_utc > {nowUtc}
                      AND coalesce(last_eligibility_attempt_at_utc, created_at_utc) <= {leasedBefore}
                    ORDER BY coalesce(last_eligibility_attempt_at_utc, created_at_utc)
                    LIMIT {batchSize}
                    FOR UPDATE SKIP LOCKED
                    """)
                .AsNoTracking()
                .Join(db.Patients, a => a.PatientId, p => p.Id, (a, p) => new PendingEligibilityCheck(a.Id, p.MedicalId))
                .ToListAsync(cancellationToken).ConfigureAwait(false);

            if (claimed.Count > 0)
            {
                var ids = claimed.Select(c => c.AppointmentId).ToList();
                await db.Appointments
                    .Where(a => ids.Contains(a.Id))
                    .ExecuteUpdateAsync(set => set.SetProperty(a => a.LastEligibilityAttemptAtUtc, nowUtc), cancellationToken)
                    .ConfigureAwait(false);
            }

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return claimed;
        }
    }

    /// <summary>
    /// UTC bounds that contain every instant whose clinic-local date is in [first, last]: local offsets lie within
    /// UTC-12 to UTC+14, so a day either side is enough. It lets the (location_id, starts_at_utc) indexes narrow the
    /// scan; the exact local-date filter does the rest.
    /// </summary>
    private static (DateTimeOffset Start, DateTimeOffset End) UtcWindow(DateOnly first, DateOnly last) =>
        (new DateTimeOffset(first.AddDays(-1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero),
         new DateTimeOffset(last.AddDays(2).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero));

    private static ConflictException SlotTaken() =>
        new("appointment.slot_taken", "This slot is no longer available.");

    private static Expression<Func<Appointment, bool>> BuildHoldsSlot()
    {
        var appointment = Expression.Parameter(typeof(Appointment), "a");
        var status = Expression.Property(appointment, nameof(Appointment.Status));
        var body = AppointmentStatuses.HoldingSlot
            .Order()
            .Select(s => (Expression)Expression.Equal(status, Expression.Constant(s)))
            .Aggregate(Expression.OrElse);
        return Expression.Lambda<Func<Appointment, bool>>(body, appointment);
    }
}
