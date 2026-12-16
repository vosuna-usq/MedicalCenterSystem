using MedicalCenter.Domain.Common;

namespace MedicalCenter.Domain.Doctors;

/// <summary>Days a doctor sees patients. The clinic opens Monday to Saturday, so Sunday is not representable (BR-01).</summary>
[Flags]
public enum WorkingDays
{
    None = 0,
    Monday = 1 << 0,
    Tuesday = 1 << 1,
    Wednesday = 1 << 2,
    Thursday = 1 << 3,
    Friday = 1 << 4,
    Saturday = 1 << 5,
    MondayToFriday = Monday | Tuesday | Wednesday | Thursday | Friday,
    MondayToSaturday = MondayToFriday | Saturday,
}

public static class WorkingDaysExtensions
{
    private static readonly (DayOfWeek Day, WorkingDays Flag)[] Days =
    [
        (DayOfWeek.Monday, WorkingDays.Monday),
        (DayOfWeek.Tuesday, WorkingDays.Tuesday),
        (DayOfWeek.Wednesday, WorkingDays.Wednesday),
        (DayOfWeek.Thursday, WorkingDays.Thursday),
        (DayOfWeek.Friday, WorkingDays.Friday),
        (DayOfWeek.Saturday, WorkingDays.Saturday),
    ];

    public static bool Includes(this WorkingDays days, DayOfWeek day) => day switch
    {
        DayOfWeek.Monday => days.HasFlag(WorkingDays.Monday),
        DayOfWeek.Tuesday => days.HasFlag(WorkingDays.Tuesday),
        DayOfWeek.Wednesday => days.HasFlag(WorkingDays.Wednesday),
        DayOfWeek.Thursday => days.HasFlag(WorkingDays.Thursday),
        DayOfWeek.Friday => days.HasFlag(WorkingDays.Friday),
        DayOfWeek.Saturday => days.HasFlag(WorkingDays.Saturday),
        _ => false,
    };

    /// <summary>True when only Monday to Saturday bits are set (and at least one of them).</summary>
    public static bool IsValid(this WorkingDays days) =>
        days != WorkingDays.None && (days & ~WorkingDays.MondayToSaturday) == 0;

    /// <summary>Builds the bit mask from API input. Sunday is refused: the clinic is closed (BR-01).</summary>
    public static WorkingDays FromDaysOfWeek(IEnumerable<DayOfWeek> days)
    {
        ArgumentNullException.ThrowIfNull(days);

        var result = WorkingDays.None;
        foreach (var day in days)
        {
            var match = Array.Find(Days, d => d.Day == day);
            if (match.Flag == WorkingDays.None)
            {
                throw new DomainException(
                    "doctor.invalid_working_day",
                    "Working days run Monday to Saturday; Sunday emergencies are a separate flag.");
            }

            result |= match.Flag;
        }

        return result;
    }

    /// <summary>The days in the mask, Monday first.</summary>
    public static IReadOnlyList<DayOfWeek> ToDaysOfWeek(this WorkingDays days) =>
        [.. Days.Where(d => days.HasFlag(d.Flag)).Select(d => d.Day)];
}
