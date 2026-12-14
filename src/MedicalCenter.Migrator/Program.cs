// One-shot job run by docker compose before the API starts (ADR-0006):
// provisions the RLS-bound application role, applies EF Core migrations and seeds reference data.
// Runs as the database owner; the API never holds DDL rights.
using MedicalCenter.Application.Abstractions;
using MedicalCenter.Infrastructure;
using MedicalCenter.Infrastructure.Persistence;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddSingleton<ICurrentUser, SystemCurrentUser>();
builder.Services.AddInfrastructure(builder.Configuration, connectionStringName: "MedicalCenterOwner");
builder.Services.AddScoped<DatabaseInitializer>();

using var host = builder.Build();
await using var scope = host.Services.CreateAsyncScope();
await scope.ServiceProvider.GetRequiredService<DatabaseInitializer>().RunAsync(CancellationToken.None);
