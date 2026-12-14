namespace MedicalCenter.Domain.Doctors;

public enum Shift
{
    Morning = 1,
    Afternoon = 2,
}

/// <summary>Clinic-local shift hours from the product spec.</summary>
public static class ShiftHours
{
    public static (TimeOnly Start, TimeOnly End) For(Shift shift) => shift switch
    {
        Shift.Morning => (new TimeOnly(8, 0), new TimeOnly(13, 0)),
        Shift.Afternoon => (new TimeOnly(13, 0), new TimeOnly(19, 0)),
        _ => throw new ArgumentOutOfRangeException(nameof(shift), shift, "Unknown shift."),
    };
}
