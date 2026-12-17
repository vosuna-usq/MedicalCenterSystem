using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;

using MedicalCenter.Api.Eligibility;
using MedicalCenter.Application.Abstractions;
using MedicalCenter.Infrastructure;
using MedicalCenter.Infrastructure.Eligibility;
using MedicalCenter.Infrastructure.Persistence;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Npgsql;

using Testcontainers.PostgreSql;

namespace MedicalCenter.IntegrationTests;

/// <summary>
/// The real API against a real Postgres in a container, prepared exactly as in production: the migrator's
/// initializer runs as the owner (role, migrations with grants and RLS, seed), and the API connects as
/// <c>app_user</c>, so row-level security is in force. The insurer is <see cref="FakeInsurer"/> (down unless a test
/// says otherwise), and the reconciliation worker's timer is off: tests run a pass with <see cref="RunEligibilityPassAsync"/>.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string SeedPassword = "Integration-Tests-1!";
    private const string AppUserPassword = "app-user-integration";

    /// <summary>The one browser origin the API accepts in these tests.</summary>
    public const string SpaOrigin = "http://spa.test";

    private readonly PostgreSqlContainer database = new PostgreSqlBuilder("postgres:18-alpine")
        .WithDatabase("medical_center")
        .WithUsername("app_owner")
        .WithPassword("owner-integration")
        .Build();

    public string OwnerConnectionString => database.GetConnectionString();

    /// <summary>The insurer every eligibility call reaches. Tests that change it restore <see cref="FakeInsurer.Mode.Down"/>.</summary>
    public FakeInsurer Insurer { get; } = new();

    public string AppUserConnectionString => new NpgsqlConnectionStringBuilder(OwnerConnectionString)
    {
        Username = DatabaseInitializer.AppRole,
        Password = AppUserPassword,
    }.ConnectionString;

    public async Task InitializeAsync()
    {
        await database.StartAsync();

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:MedicalCenterOwner"] = OwnerConnectionString,
                ["Database:AppUserPassword"] = AppUserPassword,
                ["Seed:Enabled"] = "true",
                ["Seed:DefaultPassword"] = SeedPassword,
            })
            .Build();

        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IConfiguration>(configuration)
            .AddSingleton<ICurrentUser, SystemCurrentUser>()
            .AddInfrastructure(configuration, connectionStringName: "MedicalCenterOwner")
            .AddScoped<DatabaseInitializer>();

        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<DatabaseInitializer>().RunAsync(CancellationToken.None);
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await DisposeAsync();
        await database.DisposeAsync();
        Insurer.Dispose();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:MedicalCenter", AppUserConnectionString);
        builder.UseSetting("Jwt:SigningKey", Convert.ToBase64String(RandomNumberGenerator.GetBytes(48)));
        builder.UseSetting("LoginRateLimit:PermitLimit", "100000");
        builder.UseSetting("Cors:AllowedOrigins:0", SpaOrigin);

        // Short budgets so "down" and "timing out" cost about a second, and a circuit that never opens across tests.
        builder.UseSetting("Eligibility:BaseUrl", "http://insurer.test");
        builder.UseSetting("Eligibility:TotalTimeout", "00:00:01");
        builder.UseSetting("Eligibility:AttemptTimeout", "00:00:00.300");
        builder.UseSetting("Eligibility:RetryBaseDelay", "00:00:00.010");
        builder.UseSetting("Eligibility:CircuitBreakerMinimumThroughput", "10000");
        builder.UseSetting("EligibilityReconciliation:Enabled", "false");
        builder.ConfigureTestServices(services => services
            .AddHttpClient(EligibilityRegistration.HttpClientName)
            .ConfigurePrimaryHttpMessageHandler(() => Insurer));
    }

    /// <summary>One reconciliation pass, as the timer would run it.</summary>
    public Task<MedicalCenter.Application.Eligibility.ReconciliationResult> RunEligibilityPassAsync() =>
        Services.GetRequiredService<EligibilityReconciliationWorker>().RunOnceAsync(CancellationToken.None);

    /// <summary>An HTTP client signed in as a seeded account.</summary>
    public async Task<HttpClient> SignInAsync(string email)
    {
        var client = CreateClient();
        var response = await client.PostAsJsonAsync("/auth/login", new { email, password = SeedPassword });
        response.EnsureSuccessStatusCode();
        var token = (await response.Content.ReadFromJsonAsync<LoginResponse>())!.AccessToken;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    public async Task<T?> ScalarAsOwnerAsync<T>(string sql, params object[] parameters)
    {
        await using var connection = new NpgsqlConnection(OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var value in parameters)
        {
            command.Parameters.Add(new NpgsqlParameter { Value = value });
        }

        return (T?)await command.ExecuteScalarAsync();
    }

    private sealed record LoginResponse(string AccessToken);
}

[CollectionDefinition(Name)]
public sealed class SharedApi : ICollectionFixture<ApiFactory>
{
    public const string Name = "api";
}
