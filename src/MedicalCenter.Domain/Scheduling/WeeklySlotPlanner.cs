using MedicalCenter.Domain.Common;
using MedicalCenter.Domain.Doctors;

namespace MedicalCenter.Domain.Scheduling;

/// <summary>
/// Plans one doctor's 1-hour slots for one clinic-local week, Monday to Sunday (BR-01, BR-02, ADR-0007).
/// Hours are walked in the location's local time and converted to UTC with its time zone, so a slot is always
/// "08:00 at the clinic" whatever the UTC offset is that week. Pure: it creates <see cref="Slot"/> objects and
/// leaves persistence (and idempotency) to the caller.
/// </summary>
public static class WeeklySlotPlanner
{
    /// <summary>The Monday of the week that contains <paramref name="date"/>.</summary>
    public static DateOnly WeekStartOf(DateOnly date) => date.AddDays(-(((int)date.DayOfWeek + 6) % 7));

    public static IReadOnlyList<Slot> PlanWeek(Doctor doctor, DateOnly weekStart, TimeZoneInfo timeZone)
    {
        ArgumentNullException.ThrowIfNull(doctor);
        ArgumentNullException.ThrowIfNull(timeZone);
        if (weekStart.DayOfWeek != DayOfWeek.Monday)
        {
            throw new DomainException("schedule.week_start_not_monday", "A schedule week starts on a Monday.");
        }

        if (!doctor.IsActive)
        {
            return [];
        }

        var slots = new List<Slot>();
        for (var day = 0; day < 7; day++)
        {
            var date = weekStart.AddDays(day);

            // Every hour of the day goes through Doctor.WorksAt, so the shift rule (BR-01) has one source of truth.
            for (var hour = 0; hour < 24; hour++)
            {
                var localStart = new TimeOnly(hour, 0);
                if (doctor.WorksAt(date, localStart) && ToUtc(date.ToDateTime(localStart), timeZone) is { } startsAtUtc)
                {
                    slots.Add(new Slot(doctor.LocationId, doctor.Id, startsAtUtc, timeZone));
                }
            }
        }

        return slots;
    }

    /// <summary>
    /// Converts a clinic-local wall-clock time to UTC. Daylight-saving transitions happen at night in the zones we
    /// serve, so these branches never run inside clinic hours today; they keep the generator correct if a location
    /// ever has a transition during the day (ADR-0007).
    /// <list type="bullet">
    /// <item>Gap (clocks jump forward): the local time never happens, so there is no slot.</item>
    /// <item>Overlap (clocks fall back): the local time happens twice; we take the first occurrence, so the hour gets
    /// one slot, not two.</item>
    /// </list>
    /// </summary>
    internal static DateTimeOffset? ToUtc(DateTime local, TimeZoneInfo timeZone)
    {
        if (timeZone.IsInvalidTime(local))
        {
            return null;
        }

        // In an overlap the larger offset (daylight time) is the earlier instant.
        var offset = timeZone.IsAmbiguousTime(local)
            ? timeZone.GetAmbiguousTimeOffsets(local).Max()
            : timeZone.GetUtcOffset(local);

        return new DateTimeOffset(local, offset).ToUniversalTime();
    }
}
