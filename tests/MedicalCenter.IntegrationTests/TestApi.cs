using System.Globalization;
using System.Net;
using System.Net.Http.Json;

namespace MedicalCenter.IntegrationTests;

/// <summary>Small typed helpers over the HTTP API. Statuses travel as strings, as clients see them.</summary>
internal static class TestApi
{
    private static readonly TimeZoneInfo MexicoCity = TimeZoneInfo.FindSystemTimeZoneById("America/Mexico_City");

    /// <summary>The Monday <paramref name="weeksAhead"/> weeks after this week, at the Mexico City clinics.</summary>
    public static DateOnly Monday(int weeksAhead)
    {
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, MexicoCity).DateTime);
        var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        return monday.AddDays(7 * weeksAhead);
    }

    public static string Iso(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static async Task GenerateWeekAsync(HttpClient admin, DateOnly monday)
    {
        var response = await admin.PostAsJsonAsync("/admin/schedule/generate", new { weekStart = Iso(monday) });
        response.EnsureSuccessStatusCode();
    }

    public static async Task<IReadOnlyList<SlotItem>> SearchAsync(HttpClient patient, string query)
    {
        var page = await patient.GetFromJsonAsync<Page<SlotItem>>("/slots?" + query);
        return page!.Items;
    }

    public static Task<HttpResponseMessage> BookAsync(HttpClient patient, Guid slotId) =>
        patient.PostAsJsonAsync("/appointments", new { slotId });

    public static async Task<AppointmentItem> BookOrFailAsync(HttpClient patient, Guid slotId)
    {
        var response = await BookAsync(patient, slotId);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<AppointmentItem>())!;
    }

    public sealed record Page<T>(IReadOnlyList<T> Items, bool HasMore);

    public sealed record SlotItem(Guid SlotId, Guid LocationId, Guid DoctorId, DateTimeOffset StartsAtUtc, DateTimeOffset LocalStart);

    public sealed record AppointmentItem(Guid Id, string Status, Guid SlotId, Guid LocationId, Guid DoctorId, Guid PatientId, string? CancelledBy);
}
