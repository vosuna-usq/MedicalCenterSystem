using MedicalCenter.Domain.Scheduling;

using static MedicalCenter.UnitTests.Domain.TestData;

namespace MedicalCenter.UnitTests.Domain;

public class SlotTests
{
    [Fact]
    public void Local_date_comes_from_the_location_time_zone_not_the_utc_date_OI05()
    {
        // 01:00 UTC on the 15th is 19:00 on the 14th in Mexico City.
        var slot = new Slot(LocationId, DoctorId, new DateTimeOffset(2026, 12, 15, 1, 0, 0, TimeSpan.Zero), MexicoCity);

        Assert.Equal(new DateOnly(2026, 12, 14), slot.LocalDate);
        Assert.Equal(slot.StartsAtUtc + Slot.Duration, slot.EndsAtUtc);
        Assert.True(slot.IsBookable);
    }

    [Fact]
    public void Start_must_be_utc() =>
        Assert.Throws<ArgumentException>(() =>
            new Slot(LocationId, DoctorId, new DateTimeOffset(2026, 12, 15, 8, 0, 0, TimeSpan.FromHours(-6)), MexicoCity));
}
