using MedicalCenter.Domain.Common;

namespace MedicalCenter.Domain.Locations;

/// <summary>A clinic location. Schedules are generated in its IANA <see cref="TimeZone"/> (ADR-0007).</summary>
public sealed class Location : Entity
{
    private Location() { }

    public Location(Guid id, string code, string name, string address, string timeZone)
    {
        Id = id;
        Code = code;
        Name = name;
        Address = address;
        TimeZone = timeZone;
    }

    public string Code { get; private set; } = null!;
    public string Name { get; private set; } = null!;
    public string Address { get; private set; } = null!;
    public string TimeZone { get; private set; } = null!;

    public TimeZoneInfo TimeZoneInfo => TimeZoneInfo.FindSystemTimeZoneById(TimeZone);
}
