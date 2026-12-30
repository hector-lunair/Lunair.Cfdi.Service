using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Lunair.Cfdi.Service.IntegrationTests;

public class HealthTests(CfdiApp app)
{
    [Fact]
    public async Task Service_starts_and_reports_healthy()
    {
        var response = await app.CreateClient().GetAsync("/health", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Service_does_not_start_in_production_without_a_key_vault_key()
    {
        await using var production = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(host => host.UseEnvironment("Production"));

        var exception = Assert.Throws<InvalidOperationException>(() => production.Server);

        Assert.Contains("DataProtection:KeyVaultKey", exception.Message);
    }
}
