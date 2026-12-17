using System.Text.Json.Serialization;

using MedicalCenter.Api.Eligibility;
using MedicalCenter.Api.Errors;
using MedicalCenter.Api.Security;
using MedicalCenter.Application.Abstractions;
using MedicalCenter.Application.Appointments;
using MedicalCenter.Application.Authentication;
using MedicalCenter.Application.Doctors;
using MedicalCenter.Application.Eligibility;
using MedicalCenter.Application.Scheduling;
using MedicalCenter.Infrastructure;
using MedicalCenter.Infrastructure.Eligibility;
using MedicalCenter.Infrastructure.Persistence;

using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddHttpContextAccessor();
// Requests get the JWT caller; only the eligibility worker's own scopes get the system user (SystemIdentity).
builder.Services.AddCurrentUser();
builder.Services.AddInfrastructure(builder.Configuration);

// Authentication (ADR-0005). ValidateOnStart: without a valid signing key the API fails at start-up, not on first login.
builder.Services.AddOptions<JwtOptions>()
    .Bind(builder.Configuration.GetSection(JwtOptions.SectionName))
    .ValidateDataAnnotations()
    .ValidateOnStart();
builder.Services.AddSingleton<ITokenIssuer, JwtTokenIssuer>();
builder.Services.AddScoped<LoginService>();

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<IOptions<JwtOptions>>((bearer, jwt) =>
    {
        // Keep "sub" and "role" as issued instead of renaming them to WS-* claim URIs.
        bearer.MapInboundClaims = false;
        bearer.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = jwt.Value.Issuer,
            ValidAudience = jwt.Value.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(jwt.Value.SigningKeyBytes()),
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            RequireExpirationTime = true,
            RequireSignedTokens = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            NameClaimType = AppClaims.Subject,
            RoleClaimType = AppClaims.Role,
        };
    });
builder.Services.AddAuthorizationBuilder().AddAppPolicies();

builder.Services.AddOptions<LoginRateLimit>()
    .Bind(builder.Configuration.GetSection(LoginRateLimit.SectionName))
    .ValidateDataAnnotations()
    .ValidateOnStart();
builder.Services.AddRateLimiter(_ => { });
builder.Services.AddSpaCors(builder.Configuration);
builder.Services.AddOptions<RateLimiterOptions>()
    .Configure<IOptions<LoginRateLimit>>((options, limits) => LoginRateLimit.AddPolicy(options, limits.Value));

builder.Services.AddScoped<SpecialistService>();
builder.Services.AddScoped<ScheduleService>();

// OI-03: a missing or non-positive hold duration fails at start-up, not on the first booking.
builder.Services.AddOptions<BookingOptions>()
    .Bind(builder.Configuration.GetSection(BookingOptions.SectionName))
    .ValidateDataAnnotations()
    .ValidateOnStart();
builder.Services.AddSingleton(sp => sp.GetRequiredService<IOptions<BookingOptions>>().Value);
builder.Services.AddScoped<AppointmentService>();
builder.Services.AddScoped<DoctorAgendaService>();

// Insurance eligibility (ADR-0004): the insurer behind a resilience pipeline, and the worker that resolves pending
// holds. Both option sections are validated at start-up; Eligibility:BaseUrl is required.
builder.Services.AddEligibilityClient(builder.Configuration);
builder.Services.AddOptions<EligibilityReconciliationOptions>()
    .Bind(builder.Configuration.GetSection(EligibilityReconciliationOptions.SectionName))
    .ValidateDataAnnotations()
    .ValidateOnStart();
builder.Services.AddSingleton(sp => sp.GetRequiredService<IOptions<EligibilityReconciliationOptions>>().Value);
builder.Services.AddScoped<EligibilityReconciliationService>();
builder.Services.AddSingleton<EligibilityReconciliationWorker>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<EligibilityReconciliationWorker>());

// Enums travel as names ("Morning", "Monday"); numbers are refused, so "7" can't sneak in as a day.
builder.Services.AddControllers()
    .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false)));
builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddHealthChecks()
    .AddDbContextCheck<MedicalCenterDbContext>("database");

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
}

app.UseExceptionHandler();
app.UseStatusCodePages();
// Before authentication, so a preflight (which carries no token) is answered instead of refused with 401.
app.UseCors(SpaCors.PolicyName);
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapControllers();
app.MapHealthChecks("/health").AllowAnonymous();

app.Run();

/// <summary>Entry point, public so integration tests can host the API with WebApplicationFactory.</summary>
public partial class Program;
