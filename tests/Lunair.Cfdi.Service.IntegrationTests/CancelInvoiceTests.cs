using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using Lunair.Cfdi.Service.Domain.Invoices;
using Lunair.Cfdi.Service.Infrastructure.Pac;
using Lunair.Cfdi.Service.Infrastructure.TaxAuthority;
using Microsoft.EntityFrameworkCore;

namespace Lunair.Cfdi.Service.IntegrationTests;

public sealed class CancelInvoiceTests : IDisposable
{
    private readonly CfdiApp _app;
    private readonly HttpClient _client;

    public CancelInvoiceTests(CfdiApp app)
    {
        _app = app;
        _client = app.CreateClientWithScope("cfdi.cancel cfdi.read");
        app.Pac.CancellationAnswers.Clear();
        app.Pac.CancellationRequests.Clear();
        app.TaxAuthority.Status = null;
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _client.Dispose();

    [Fact]
    public async Task Cancels_an_invoice_with_a_signed_request()
    {
        var uuid = await SaveStampedAsync();

        var response = await CancelAsync(uuid, "02");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Cancelled", (string?)(await ReadAsync(response))["status"]);
        var request = Encoding.UTF8.GetString(Assert.Single(_app.Pac.CancellationRequests));
        Assert.Contains(uuid.ToString().ToUpperInvariant(), request);
        Assert.Contains("SignatureValue", request);

        // It is final: the PAC isn't asked again.
        Assert.Equal(HttpStatusCode.OK, (await CancelAsync(uuid, "03")).StatusCode);
        Assert.Single(_app.Pac.CancellationRequests);
        Assert.Equal("02", (await FindAsync(uuid)).Cancellation!.Reason);
    }

    [Fact]
    public async Task Received_request_is_not_a_cancellation_until_it_is_confirmed()
    {
        var uuid = await SaveStampedAsync();
        _app.Pac.CancellationAnswers.Enqueue(new CancellationResult.Received());
        // On a retry, an error with the account says nothing about the first request.
        _app.Pac.CancellationAnswers.Enqueue(new CancellationResult.Refused("601"));

        var response = await CancelAsync(uuid, "02");
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal("Requested", (string?)(await ReadAsync(response))["status"]);
        Assert.Equal(HttpStatusCode.Accepted, (await CancelAsync(uuid, "02")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await CancelAsync(uuid, "03")).StatusCode);

        _app.TaxAuthority.Status = new TaxStatus("Vigente", "Cancelable con aceptación", "En proceso");
        Assert.Equal("Requested", (string?)(await CheckAsync(uuid))["cancellationStatus"]);

        _app.TaxAuthority.Status = new TaxStatus("Cancelado", "Cancelable con aceptación", "Plazo vencido");
        Assert.Equal("Cancelled", (string?)(await CheckAsync(uuid))["cancellationStatus"]);
        Assert.NotNull((await FindAsync(uuid)).Cancellation!.ConfirmedAt);
    }

    [Fact]
    public async Task Cancellation_that_the_recipient_rejects_can_be_requested_again()
    {
        var uuid = await SaveStampedAsync();
        _app.Pac.CancellationAnswers.Enqueue(new CancellationResult.Unknown("timeout"));
        Assert.Equal(HttpStatusCode.Accepted, (await CancelAsync(uuid, "02")).StatusCode);

        _app.TaxAuthority.Status = new TaxStatus("Vigente", "Cancelable con aceptación", "Solicitud rechazada");
        Assert.Equal("Rejected", (string?)(await CheckAsync(uuid))["cancellationStatus"]);

        Assert.Equal(HttpStatusCode.OK, (await CancelAsync(uuid, "03")).StatusCode);
        Assert.Equal("03", (await FindAsync(uuid)).Cancellation!.Reason);
    }

    [Fact]
    public async Task Failed_requests_explain_what_happened()
    {
        var uuid = await SaveStampedAsync();
        _app.Pac.CancellationAnswers.Enqueue(new CancellationResult.Rejected("204: not cancellable"));
        _app.Pac.CancellationAnswers.Enqueue(new CancellationResult.Refused("205: not found yet"));

        var rejected = await CancelAsync(uuid, "02");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, rejected.StatusCode);
        Assert.Equal("204: not cancellable", (string?)(await ReadAsync(rejected))["detail"]);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await CancelAsync(uuid, "02")).StatusCode);
        Assert.Equal(CancellationStatus.Rejected, (await FindAsync(uuid)).Cancellation!.Status);
    }

    [Fact]
    public async Task Cancellation_outside_this_service_is_saved()
    {
        var uuid = await SaveStampedAsync();
        _app.TaxAuthority.Status = new TaxStatus("Cancelado", null, "Cancelado sin aceptación");

        await CheckAsync(uuid);

        var invoice = await _client.GetFromJsonAsync<JsonNode>($"/invoices/{uuid}", Token);
        Assert.Equal("Cancelled", (string?)invoice!["cancellationStatus"]);
        Assert.Equal("EKU9003173C9", (string?)invoice["issuerRfc"]);
    }

    [Fact]
    public async Task Status_is_unavailable_when_the_sat_does_not_answer() =>
        Assert.Equal(HttpStatusCode.ServiceUnavailable,
            (await _client.GetAsync($"/invoices/{await SaveStampedAsync()}/tax-status", Token)).StatusCode);

    [Theory]
    [InlineData("01", false)]
    [InlineData("02", true)]
    [InlineData("05", false)]
    public async Task Replacement_is_only_for_reason_01(string reason, bool hasReplacement)
    {
        var response = await CancelAsync(await SaveStampedAsync(), reason, hasReplacement ? Guid.NewGuid() : null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(_app.Pac.CancellationRequests);
    }

    [Fact]
    public async Task Issuer_needs_a_csd()
    {
        var uuid = await SaveStampedAsync("AAA010101AAA");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await CancelAsync(uuid, "02")).StatusCode);
        Assert.Null((await FindAsync(uuid)).Cancellation);
    }

    [Fact]
    public async Task Unknown_invoices_are_not_found()
    {
        var uuid = Guid.NewGuid();

        Assert.Equal(HttpStatusCode.NotFound, (await CancelAsync(uuid, "02")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync($"/invoices/{uuid}", Token)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync($"/invoices/{uuid}/tax-status", Token)).StatusCode);
    }

    [Fact]
    public async Task Each_action_needs_its_own_scope()
    {
        using var reader = _app.CreateClientWithScope("cfdi.read cfdi.issue");
        using var canceller = _app.CreateClientWithScope("cfdi.cancel");
        var url = $"/invoices/{Guid.NewGuid()}";

        var response = await reader.PostAsJsonAsync($"{url}/cancellation", new { reason = "02" }, Token);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await canceller.GetAsync(url, Token)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await canceller.GetAsync($"{url}/tax-status", Token)).StatusCode);
    }

    private Task<HttpResponseMessage> CancelAsync(Guid uuid, string reason, Guid? replacementUuid = null) =>
        _client.PostAsJsonAsync($"/invoices/{uuid}/cancellation", new { reason, replacementUuid }, Token);

    private async Task<JsonNode> CheckAsync(Guid uuid) =>
        (await _client.GetFromJsonAsync<JsonNode>($"/invoices/{uuid}/tax-status", Token))!;

    private static async Task<JsonNode> ReadAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonNode>(Token))!;

    private Task<Invoice> FindAsync(Guid uuid) =>
        _app.WithDatabaseAsync(database => database.Invoices.SingleAsync(i => i.Uuid == uuid, Token));

    private Task<Guid> SaveStampedAsync(string issuerRfc = "EKU9003173C9") => _app.WithDatabaseAsync(async database =>
    {
        var uuid = Guid.NewGuid();
        var invoice = new Invoice
        {
            Type = InvoiceType.Income,
            IssuerRfc = issuerRfc,
            ReceiverRfc = "URE180429TM6",
            Total = 116.00m,
            Currency = "MXN",
            CreatedAt = DateTimeOffset.UtcNow,
            SealedXml = uuid.ToByteArray(),
            IdempotencyKey = uuid.ToString(),
            RequestHash = [1],
        };
        invoice.Submit("Fake");
        invoice.Stamp(uuid, [1], DateTimeOffset.UtcNow);
        database.Invoices.Add(invoice);
        await database.SaveChangesAsync(Token);
        return uuid;
    });
}
