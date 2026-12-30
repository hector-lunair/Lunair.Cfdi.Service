using Lunair.Cfdi.Service.Infrastructure.Persistence;
using Lunair.Cfdi.Service.IntegrationTests;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;

[assembly: AssemblyFixture(typeof(CfdiApp))]

namespace Lunair.Cfdi.Service.IntegrationTests;

/// <summary>Runs the app in memory, in Development, against a temporary PostgreSQL container shared by all tests.</summary>
public sealed class CfdiApp : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer _database = new PostgreSqlBuilder("postgres:18-alpine").Build();

    public async ValueTask InitializeAsync()
    {
        await _database.StartAsync();
        _ = Server; // Starts the app once, before tests run in parallel.
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await _database.DisposeAsync();
    }

    /// <summary>Runs an action with its own database context, as each request has.</summary>
    public async Task<T> WithServicesAsync<T>(Func<IServiceProvider, Task<T>> action)
    {
        await using var scope = Services.CreateAsyncScope();
        return await action(scope.ServiceProvider);
    }

    public Task<T> WithDatabaseAsync<T>(Func<CfdiDbContext, Task<T>> action) =>
        WithServicesAsync(services => action(services.GetRequiredService<CfdiDbContext>()));

    protected override void ConfigureWebHost(IWebHostBuilder builder) =>
        builder.UseSetting("ConnectionStrings:DefaultConnection", _database.GetConnectionString());
}
