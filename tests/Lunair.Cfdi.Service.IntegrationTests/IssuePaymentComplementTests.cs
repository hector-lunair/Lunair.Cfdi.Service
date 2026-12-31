using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using Lunair.Cfdi.Service.Domain.Invoices;
using Microsoft.EntityFrameworkCore;

namespace Lunair.Cfdi.Service.IntegrationTests;

[Collection("Issue invoices")]
public sealed class IssuePaymentComplementTests : IDisposable
{
    private readonly CfdiApp _app;
    private readonly HttpClient _client;
    private readonly string _key = Guid.NewGuid().ToString();

    public IssuePaymentComplementTests(CfdiApp app)
    {
        _app = app;
        _client = app.CreateClientWithScope("cfdi.issue");
        app.Pac.Answers.Clear();
        app.Pac.Requests.Clear();
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _client.Dispose();

    [Fact]
    public async Task Issues_a_payment_complement()
    {
        var body = CreateBody();
        body["relatedInvoices"] = new JsonArray(new JsonObject { ["type"] = "04", ["uuids"] = new JsonArray(Guid.NewGuid()) });

        Assert.Equal(HttpStatusCode.Created, (await PostAsync(body)).StatusCode);

        var saved = await _app.WithDatabaseAsync(
            database => database.Invoices.SingleAsync(i => i.IdempotencyKey == _key, Token));
        Assert.Equal(
            (InvoiceType.Payment, StampingStatus.Stamped, 0m, "XXX"), (saved.Type, saved.Status, saved.Total, saved.Currency));
        XNamespace pago20 = "http://www.sat.gob.mx/Pagos20";
        var root = XDocument.Load(new MemoryStream(_app.Pac.Requests.Single())).Root!;
        Assert.Equal("58.00", (string?)root.Descendants(pago20 + "Totales").Single().Attribute("MontoTotalPagos"));
    }

    [Theory]
    [InlineData("payments", "[]")]
    [InlineData("payments", "[null]")]
    [InlineData("placeOfIssue", "\"1\"")]
    [InlineData("relatedInvoices", """[{ "type": "01", "uuids": ["5fb2822e-396d-4725-8521-cdc4bdd20ccf"] }]""")]
    public async Task Invalid_data_is_not_sent_to_the_pac(string field, string value) =>
        await AssertInvalidAsync(body => body, field, value);

    [Fact]
    public async Task Receiver_must_use_it_for_payments() =>
        await AssertInvalidAsync(body => body["receiver"]!, "cfdiUse", "\"G03\"");

    [Theory]
    [InlineData("date", "\"2026-12-30T10:00:00Z\"")]
    [InlineData("date", "\"2026-12-30T10:00:00.5\"")]
    [InlineData("paymentForm", "\"99\"")]
    [InlineData("currency", "\"JPY\"")]
    [InlineData("currency", "\"USD\"")]
    [InlineData("exchangeRate", "20")]
    [InlineData("amount", "0")]
    [InlineData("amount", "58.001")]
    [InlineData("amount", "57.99")]
    [InlineData("invoices", "[]")]
    [InlineData("invoices", "[null]")]
    public async Task Invalid_payments_are_not_sent_to_the_pac(string field, string value) =>
        await AssertInvalidAsync(body => body["payments"]![0]!, field, value);

    [Theory]
    [InlineData("uuid", "\"00000000-0000-0000-0000-000000000000\"")]
    [InlineData("currency", "\"JPY\"")]
    [InlineData("currency", "\"USD\"")]
    [InlineData("equivalence", "1")]
    [InlineData("installment", "0")]
    [InlineData("total", "115")]
    [InlineData("previousBalance", "57")]
    [InlineData("amountPaid", "0")]
    [InlineData("taxObject", "\"01\"")]
    [InlineData("transferredTaxes", "[]")]
    [InlineData("transferredTaxes", "[null]")]
    [InlineData("transferredTaxes", """[{ "tax": "002", "rate": 0.16, "base": 0 }]""")]
    [InlineData("transferredTaxes", """[{ "tax": "999", "rate": 0.16, "base": 100 }]""")]
    [InlineData("withheldTaxes", """[{ "tax": "001", "rate": 0.1, "base": -1 }]""")]
    public async Task Invalid_paid_invoices_are_not_sent_to_the_pac(string field, string value) =>
        await AssertInvalidAsync(body => body["payments"]![0]!["invoices"]![0]!, field, value);

    // The first payment, of half of an invoice of 116.
    internal static JsonObject CreateSample()
    {
        var body = IssueIncomeInvoiceTests.CreateSample();
        foreach (var field in new[] { "paymentForm", "paymentMethod", "items" })
        {
            body.Remove(field);
        }

        body["receiver"]!["cfdiUse"] = "CP01";
        body["payments"] = JsonNode.Parse("""
            [
              {
                "date": "2026-12-29T12:00:00",
                "paymentForm": "03",
                "amount": 58,
                "operationNumber": "SPEI-1",
                "invoices": [
                  {
                    "uuid": "5fb2822e-396d-4725-8521-cdc4bdd20ccf",
                    "series": "F",
                    "folio": "1",
                    "installment": 1,
                    "total": 116,
                    "previousBalance": 116,
                    "amountPaid": 58,
                    "taxObject": "02",
                    "transferredTaxes": [{ "tax": "002", "rate": 0.16, "base": 100 }]
                  }
                ]
              }
            ]
            """);
        return body;
    }

    private JsonObject CreateBody()
    {
        var body = CreateSample();
        body["folio"] = _key;
        return body;
    }

    private async Task AssertInvalidAsync(Func<JsonObject, JsonNode> select, string field, string value)
    {
        var body = CreateBody();
        select(body)[field] = JsonNode.Parse(value);

        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(body)).StatusCode);
        Assert.Empty(_app.Pac.Requests);
    }

    private async Task<HttpResponseMessage> PostAsync(JsonObject body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/invoices/payment") { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", _key);
        return await _client.SendAsync(request, Token);
    }
}
