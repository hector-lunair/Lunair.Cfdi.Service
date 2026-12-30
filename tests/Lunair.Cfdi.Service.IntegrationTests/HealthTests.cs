using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Lunair.Cfdi.Service.IntegrationTests;

public class HealthTests(WebApplicationFactory<Program> app) : IClassFixture<WebApplicationFactory<Program>>
{
    [Fact]
    public async Task Service_starts_and_reports_healthy()
    {
        var response = await app.CreateClient().GetAsync("/health", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
