using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Lunair.Cfdi.Service.UnitTests;

namespace Lunair.Cfdi.Service.IntegrationTests;

public sealed class UploadDigitalSealTests(CfdiApp app)
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Returns_the_data_of_the_certificate_without_secrets()
    {
        var response = await PostAsync(CreateBody());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = (await response.Content.ReadFromJsonAsync<JsonObject>(Token))!;
        Assert.Equal(TestCertificate.Load().Number, (string?)body["number"]);
        Assert.Equal("EKU9003173C9", (string?)body["rfc"]);
        Assert.Equal(["number", "rfc", "validFrom", "validTo"], body.Select(property => property.Key));
    }

    [Fact]
    public async Task Invalid_csd_is_rejected_with_the_reason()
    {
        var wrongPassword = CreateBody();
        wrongPassword["password"] = "wrong-secret";
        var fiel = CreateBody();
        fiel["certificate"] = Convert.ToBase64String(TestCertificate.Read("EKU9003173C9-fiel.cer"));

        var response = await PostAsync(wrongPassword);
        var text = await response.Content.ReadAsStringAsync(Token);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Contains("password is wrong", text);
        Assert.DoesNotContain("wrong-secret", text);

        response = await PostAsync(fiel);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Contains("FIEL", await response.Content.ReadAsStringAsync(Token));
    }

    [Theory]
    [InlineData("certificate", "\"\"")]
    [InlineData("certificate", "\"not base64!\"")]
    [InlineData("privateKey", "null")]
    [InlineData("password", "\"\"")]
    public async Task Incomplete_data_is_a_bad_request(string field, string value)
    {
        var body = CreateBody();
        body[field] = JsonNode.Parse(value);

        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(body)).StatusCode);
    }

    [Fact]
    public async Task Files_that_are_too_large_are_a_bad_request()
    {
        var body = CreateBody();
        body["certificate"] = Convert.ToBase64String(new byte[10_001]);

        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(body)).StatusCode);
    }

    [Fact]
    public async Task Issuing_invoices_does_not_allow_uploading_csds()
    {
        Assert.Equal(HttpStatusCode.Forbidden, (await PostAsync(CreateBody(), "cfdi.issue")).StatusCode);

        var response = await app.CreateClient().PostAsJsonAsync("/digital-seals", CreateBody(), Token);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static JsonObject CreateBody() => new()
    {
        ["certificate"] = Convert.ToBase64String(TestCertificate.Read("EKU9003173C9.cer")),
        ["privateKey"] = Convert.ToBase64String(TestCertificate.Key),
        ["password"] = TestCertificate.Password,
    };

    private async Task<HttpResponseMessage> PostAsync(JsonObject body, string scope = "cfdi.digital-seals")
    {
        using var client = app.CreateClientWithScope(scope);
        return await client.PostAsJsonAsync("/digital-seals", body, Token);
    }
}
