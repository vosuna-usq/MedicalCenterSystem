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
}
