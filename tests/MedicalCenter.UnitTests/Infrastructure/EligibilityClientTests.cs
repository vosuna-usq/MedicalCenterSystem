using System.Diagnostics;
using System.Net;
using System.Text;

using MedicalCenter.Application.Eligibility;
using MedicalCenter.Infrastructure.Eligibility;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace MedicalCenter.UnitTests.Infrastructure;

/// <summary>
/// The real typed client and resilience pipeline, with the network replaced by a scripted handler. Timings are
/// shortened through configuration; the mapping to outcomes is what is under test.
/// </summary>
public sealed class EligibilityClientTests : IDisposable
{
    private readonly ScriptedHandler insurer = new();
    private readonly List<ServiceProvider> providers = [];

    public void Dispose()
    {
        providers.ForEach(p => p.Dispose());
        insurer.Dispose();
    }

    private IEligibilityClient Client(Dictionary<string, string?>? overrides = null)
    {
        var settings = new Dictionary<string, string?>
        {
            ["Eligibility:BaseUrl"] = "http://insurer.test",
            ["Eligibility:TotalTimeout"] = "00:00:02",
            ["Eligibility:AttemptTimeout"] = "00:00:00.300",
            ["Eligibility:RetryBaseDelay"] = "00:00:00.010",
        };
        foreach (var (key, value) in overrides ?? [])
        {
            settings[key] = value;
        }

        var services = new ServiceCollection()
            .AddLogging()
            .AddEligibilityClient(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
        services.AddHttpClient(EligibilityRegistration.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => insurer);
        var provider = services.BuildServiceProvider();
        providers.Add(provider);
        return provider.GetRequiredService<IEligibilityClient>();
    }

    [Theory]
    [InlineData("""{"eligible":true}""", EligibilityOutcome.Eligible)]
    [InlineData("""{"eligible":false}""", EligibilityOutcome.NotEligible)]
    public async Task A_200_answer_is_the_insurers_verdict(string body, EligibilityOutcome expected)
    {
        insurer.Respond(_ => Json(HttpStatusCode.OK, body));

        Assert.Equal(expected, await Client().CheckAsync("MC-1", CancellationToken.None));

        var request = Assert.Single(insurer.Requests);
        Assert.Equal("http://insurer.test/eligibility", request.Uri);
        Assert.Contains("\"medicalId\":\"MC-1\"", request.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_base_url_with_a_path_keeps_it()
    {
        insurer.Respond(_ => Json(HttpStatusCode.OK, """{"eligible":true}"""));

        await Client(new() { ["Eligibility:BaseUrl"] = "http://insurer.test/api/v1" }).CheckAsync("MC-1", CancellationToken.None);

        Assert.Equal("http://insurer.test/api/v1/eligibility", Assert.Single(insurer.Requests).Uri);
    }

    [Fact]
    public async Task Persistent_server_errors_are_retried_twice_then_Unknown()
    {
        insurer.Respond(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError));

        Assert.Equal(EligibilityOutcome.Unknown, await Client().CheckAsync("MC-1", CancellationToken.None));
        Assert.Equal(3, insurer.Requests.Count);
    }

    [Fact]
    public async Task A_transient_server_error_is_retried_and_the_answer_used()
    {
        insurer.Respond(n => n == 1 ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) : Json(HttpStatusCode.OK, """{"eligible":true}"""));

        Assert.Equal(EligibilityOutcome.Eligible, await Client().CheckAsync("MC-1", CancellationToken.None));
        Assert.Equal(2, insurer.Requests.Count);
    }

    [Fact]
    public async Task A_429_is_retried_after_the_Retry_After_delay()
    {
        insurer.Respond(n =>
        {
            if (n > 1)
            {
                return Json(HttpStatusCode.OK, """{"eligible":true}""");
            }

            var throttled = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            throttled.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(1));
            return throttled;
        });
        var started = Stopwatch.GetTimestamp();

        Assert.Equal(EligibilityOutcome.Eligible, await Client().CheckAsync("MC-1", CancellationToken.None));
        Assert.True(Stopwatch.GetElapsedTime(started) >= TimeSpan.FromMilliseconds(900), "Retry-After was not honoured");
    }

    [Fact]
    public async Task Exhausted_429s_are_Unknown()
    {
        insurer.Respond(_ => new HttpResponseMessage(HttpStatusCode.TooManyRequests));

        Assert.Equal(EligibilityOutcome.Unknown, await Client().CheckAsync("MC-1", CancellationToken.None));
        Assert.Equal(3, insurer.Requests.Count);
    }

    [Fact]
    public async Task A_slow_insurer_is_cut_off_by_the_timeouts_and_is_Unknown()
    {
        insurer.Respond(async (_, ct) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(10), ct);
            return Json(HttpStatusCode.OK, """{"eligible":true}""");
        });
        var started = Stopwatch.GetTimestamp();

        Assert.Equal(EligibilityOutcome.Unknown, await Client().CheckAsync("MC-1", CancellationToken.None));
        Assert.True(Stopwatch.GetElapsedTime(started) < TimeSpan.FromSeconds(3), "The total timeout did not cut the call off");
    }

    [Fact]
    public async Task An_unreachable_insurer_is_Unknown()
    {
        insurer.Respond(_ => throw new HttpRequestException("Connection refused"));

        Assert.Equal(EligibilityOutcome.Unknown, await Client().CheckAsync("MC-1", CancellationToken.None));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    public async Task An_unreadable_answer_is_Unknown(string body)
    {
        insurer.Respond(_ => Json(HttpStatusCode.OK, body));

        Assert.Equal(EligibilityOutcome.Unknown, await Client().CheckAsync("MC-1", CancellationToken.None));
    }

    [Fact]
    public async Task An_open_circuit_answers_Unknown_without_calling_the_insurer()
    {
        insurer.Respond(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError));
        var client = Client(new()
        {
            ["Eligibility:MaxRetryAttempts"] = "1",
            ["Eligibility:CircuitBreakerMinimumThroughput"] = "2",
        });
        await client.CheckAsync("MC-1", CancellationToken.None); // two failed attempts: the circuit opens
        var callsBefore = insurer.Requests.Count;

        Assert.Equal(EligibilityOutcome.Unknown, await client.CheckAsync("MC-1", CancellationToken.None));
        Assert.Equal(callsBefore, insurer.Requests.Count);
    }

    [Fact]
    public async Task The_callers_own_cancellation_is_not_swallowed()
    {
        insurer.Respond(async (_, ct) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(10), ct);
            return Json(HttpStatusCode.OK, """{"eligible":true}""");
        });
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Client().CheckAsync("MC-1", cancellation.Token));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not-a-url")]
    [InlineData("ftp://insurer.test")]
    public void A_missing_or_invalid_base_url_fails_validation(string? baseUrl)
    {
        using var services = new ServiceCollection()
            .AddEligibilityClient(new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["Eligibility:BaseUrl"] = baseUrl })
                .Build())
            .BuildServiceProvider();

        Assert.ThrowsAny<Exception>(() => services.GetRequiredService<IOptions<EligibilityOptions>>().Value);
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private sealed class ScriptedHandler : HttpMessageHandler
    {
        private Func<int, CancellationToken, Task<HttpResponseMessage>> respond =
            (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotImplemented));

        public List<(string Uri, string Body)> Requests { get; } = [];

        public void Respond(Func<int, HttpResponseMessage> answer) => respond = (n, _) => Task.FromResult(answer(n));

        public void Respond(Func<int, CancellationToken, Task<HttpResponseMessage>> answer) => respond = answer;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            int number;
            lock (Requests)
            {
                Requests.Add((request.RequestUri!.ToString(), body));
                number = Requests.Count;
            }

            return await respond(number, cancellationToken);
        }
    }
}
