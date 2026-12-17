using System.Net;
using System.Net.Http.Json;

using MedicalCenter.Infrastructure.Persistence.Seed;

namespace MedicalCenter.IntegrationTests;

/// <summary>What the Angular SPA relies on: CORS for its origin only, and the location catalogue.</summary>
[Collection(SharedApi.Name)]
public sealed class SpaAccessTests(ApiFactory api)
{
    [Fact]
    public async Task A_preflight_from_the_spa_origin_is_answered_without_a_token()
    {
        var response = await PreflightAsync(ApiFactory.SpaOrigin);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(ApiFactory.SpaOrigin, Header(response, "Access-Control-Allow-Origin"));
        Assert.Contains("POST", Header(response, "Access-Control-Allow-Methods"), StringComparison.Ordinal);
        Assert.False(response.Headers.Contains("Access-Control-Allow-Credentials"));
    }

    [Fact]
    public async Task Another_origin_gets_no_cors_headers()
    {
        var response = await PreflightAsync("http://evil.test");

        Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
    }

    /// <summary>Without the header on errors, the browser hides the ProblemDetails code from the SPA.</summary>
    [Fact]
    public async Task Error_responses_carry_the_cors_headers_and_expose_Location()
    {
        var patient = await api.SignInAsync("patient030@medicalcenter.local");
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/appointments/{Guid.NewGuid()}");
        request.Headers.Add("Origin", ApiFactory.SpaOrigin);

        var response = await patient.SendAsync(request);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(ApiFactory.SpaOrigin, Header(response, "Access-Control-Allow-Origin"));
        Assert.Contains("Location", Header(response, "Access-Control-Expose-Headers"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Any_signed_in_user_lists_the_three_locations_with_their_time_zones()
    {
        var doctor = await api.SignInAsync("doctor01.cen@medicalcenter.local");

        var locations = await doctor.GetFromJsonAsync<IReadOnlyList<LocationItem>>("/locations");

        Assert.Equal(3, locations!.Count);
        Assert.Contains(locations, l => l.Id == SeedIds.CentralLocation && !string.IsNullOrEmpty(l.TimeZone));
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.CreateClient().GetAsync("/locations")).StatusCode);
    }

    private async Task<HttpResponseMessage> PreflightAsync(string origin)
    {
        using var request = new HttpRequestMessage(HttpMethod.Options, "/appointments");
        request.Headers.Add("Origin", origin);
        request.Headers.Add("Access-Control-Request-Method", "POST");
        request.Headers.Add("Access-Control-Request-Headers", "authorization,content-type");
        return await api.CreateClient().SendAsync(request);
    }

    private static string Header(HttpResponseMessage response, string name) =>
        string.Join(",", response.Headers.TryGetValues(name, out var values) ? values : []);

    private sealed record LocationItem(Guid Id, string Code, string Name, string TimeZone);
}
