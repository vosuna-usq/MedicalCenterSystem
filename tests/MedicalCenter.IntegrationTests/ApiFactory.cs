using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;

using MedicalCenter.Application.Abstractions;
using MedicalCenter.Infrastructure;
using MedicalCenter.Infrastructure.Persistence;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Npgsql;

using Testcontainers.PostgreSql;

namespace MedicalCenter.IntegrationTests;

/// <summary>
/// The real API against a real Postgres in a container, prepared exactly as in production: the migrator's
/// initializer runs as the owner (role, migrations with grants and RLS, seed), and the API connects as
/// <c>app_user</c>, so row-level security is in force.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string SeedPassword = "Integration-Tests-1!";
    private const string AppUserPassword = "app-user-integration";

    private readonly PostgreSqlContainer database = new PostgreSqlBuilder("postgres:18-alpine")
        .WithDatabase("medical_center")
        .WithUsername("app_owner")
        .WithPassword("owner-integration")
        .Build();

    public string OwnerConnectionString => database.GetConnectionString();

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
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:MedicalCenter", AppUserConnectionString);
        builder.UseSetting("Jwt:SigningKey", Convert.ToBase64String(RandomNumberGenerator.GetBytes(48)));
        builder.UseSetting("LoginRateLimit:PermitLimit", "100000");
    }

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
