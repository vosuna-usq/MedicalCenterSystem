namespace MedicalCenter.Application.Abstractions;

/// <summary>
/// Which locations the caller may read and write (ADR-0002).
/// <list type="bullet">
/// <item><see cref="All"/>: patients (search every location) and trusted background jobs.</item>
/// <item><see cref="For"/>: administrators and doctors, bound to one location.</item>
/// <item><see cref="None"/>: anonymous callers. Fails closed: no location-owned rows are visible.</item>
/// </list>
/// </summary>
public readonly record struct LocationScope
{
    private LocationScope(bool isAll, Guid? locationId)
    {
        IsAll = isAll;
        LocationId = locationId;
    }

    public bool IsAll { get; }
    public Guid? LocationId { get; }

    public static LocationScope All { get; } = new(true, null);
    public static LocationScope None { get; } = new(false, null);
    public static LocationScope For(Guid locationId) => new(false, locationId);

    public bool Allows(Guid locationId) => IsAll || LocationId == locationId;

    /// <summary>Value written to the Postgres session setting <c>app.location_scope</c>.</summary>
    public string ToDatabaseSetting() => IsAll ? "all" : LocationId?.ToString() ?? string.Empty;
}
