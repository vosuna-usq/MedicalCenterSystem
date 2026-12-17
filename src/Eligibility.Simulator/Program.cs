// Simulated insurance-eligibility service (ADR-0004). It behaves like the real insurer is described: 100 ms to 3 s
// latency, about 20% server errors and some 429s with Retry-After. Every fault is configurable at start-up
// (section "Faults") and at run time (PUT /faults), so the load test and a demo can switch it to healthy, flaky or down.
using Eligibility.Simulator;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();
builder.Services.AddHealthChecks();
builder.Services.AddOptions<FaultSettings>()
    .Bind(builder.Configuration.GetSection(FaultSettings.SectionName))
    .Validate(f => f.IsValid(), FaultSettings.ValidationMessage)
    .ValidateOnStart();
builder.Services.AddSingleton<FaultState>();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapHealthChecks("/health");

app.MapPost("/eligibility", async (EligibilityRequest request, FaultState faults, CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(request.MedicalId))
    {
        return Results.Problem("medicalId is required.", statusCode: StatusCodes.Status400BadRequest);
    }

    var settings = faults.Current;
    if (settings.Down)
    {
        return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
    }

    await Task.Delay(settings.NextLatency(), cancellationToken);

    var roll = Random.Shared.NextDouble();
    if (roll < settings.TooManyRequestsRate)
    {
        return new TooManyRequests(settings.RetryAfterSeconds);
    }

    if (roll < settings.TooManyRequestsRate + settings.ServerErrorRate)
    {
        return Results.StatusCode(StatusCodes.Status500InternalServerError);
    }

    // Seeded data: every 10th patient's medical id ends in X, and those are not covered.
    var eligible = !request.MedicalId.Trim().EndsWith('X');
    return Results.Ok(new EligibilityResponse(eligible));
});

// Fault switch for demos and the load test. Unauthenticated: compose publishes the simulator on :5090 for local use
// only (OI-18). The API never exposes it.
app.MapGet("/faults", (FaultState faults) => faults.Current);
app.MapPut("/faults", (FaultSettings settings, FaultState faults) =>
    settings.IsValid()
        ? Results.Ok(faults.Current = settings)
        : Results.Problem(FaultSettings.ValidationMessage, statusCode: StatusCodes.Status400BadRequest));

app.Run();

internal sealed record EligibilityRequest(string? MedicalId);

internal sealed record EligibilityResponse(bool Eligible);
