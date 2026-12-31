using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using Lunair.Cfdi.Service.Domain.Invoices;
using Lunair.Cfdi.Service.Infrastructure.Pac;
using Microsoft.EntityFrameworkCore;

namespace Lunair.Cfdi.Service.IntegrationTests;

// They share the fake PAC, so they can't run at the same time.
[Collection("Issue invoices")]
public sealed class IssueIncomeInvoiceTests : IDisposable
{
    private readonly CfdiApp _app;
    private readonly HttpClient _client;
    private readonly string _key = Guid.NewGuid().ToString();

    public IssueIncomeInvoiceTests(CfdiApp app)
    {
        _app = app;
        _client = app.CreateClientWithScope("openid cfdi.issue");
        app.Pac.Answers.Clear();
        app.Pac.Requests.Clear();
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _client.Dispose();

    [Fact]
    public async Task Issues_an_invoice_and_saves_the_stamp()
    {
        var response = await PostAsync(CreateBody());

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await ReadAsync(response);
        Assert.Equal("Stamped", (string?)body["status"]);
        Assert.Equal(116.00m, (decimal?)body["total"]);

        var saved = await FindAsync();
        Assert.Equal(StampingStatus.Stamped, saved.Status);
        Assert.Equal(saved.Uuid, (Guid?)body["uuid"]);
        Assert.Equal(saved.StampedXml, Convert.FromBase64String((string)body["stampedXml"]!));
        Assert.Equal(_app.Pac.Requests.Single(), saved.SealedXml);
    }

    [Fact]
    public async Task Sends_the_invoice_that_it_replaces_to_the_pac()
    {
        var replaced = Guid.NewGuid();
        var body = CreateBody();
        body["relatedInvoices"] = new JsonArray(new JsonObject { ["type"] = "04", ["uuids"] = new JsonArray(replaced) });

        Assert.Equal(HttpStatusCode.Created, (await PostAsync(body)).StatusCode);

        XNamespace cfdi = "http://www.sat.gob.mx/cfd/4";
        var related = XDocument.Load(new MemoryStream(_app.Pac.Requests.Single())).Root!.Element(cfdi + "CfdiRelacionados")!;
        Assert.Equal("04", (string?)related.Attribute("TipoRelacion"));
        Assert.Equal(replaced, (Guid?)related.Element(cfdi + "CfdiRelacionado")!.Attribute("UUID"));
    }

    [Fact]
    public async Task Uses_the_current_date_by_default()
    {
        var body = CreateBody();
        body.Remove("date");

        Assert.Equal(HttpStatusCode.Created, (await PostAsync(body)).StatusCode);
    }

    [Fact]
    public async Task Repeating_a_request_returns_the_same_invoice()
    {
        var first = await ReadAsync(await PostAsync(CreateBody()));
        var second = await ReadAsync(await PostAsync(CreateBody()));

        Assert.Equal((string?)first["uuid"], (string?)second["uuid"]);
        Assert.Single(_app.Pac.Requests);
    }

    [Fact]
    public async Task Requests_at_the_same_time_issue_a_single_invoice()
    {
        var responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => PostAsync(CreateBody())));

        Assert.All(responses, r => Assert.True(r.StatusCode is HttpStatusCode.Created or HttpStatusCode.Conflict));
        Assert.Contains(responses, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Single(_app.Pac.Requests.Select(Convert.ToBase64String).Distinct());
        Assert.Equal(StampingStatus.Stamped, (await FindAsync()).Status);
    }

    [Fact]
    public async Task Key_cannot_be_reused_for_a_different_invoice()
    {
        await PostAsync(CreateBody());
        var other = CreateBody();
        other["folio"] = "2";

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await PostAsync(other)).StatusCode);
        Assert.Single(_app.Pac.Requests);
    }

    [Fact]
    public async Task Identical_invoice_with_another_key_is_not_sent_to_the_pac()
    {
        await PostAsync(CreateBody());

        Assert.Equal(HttpStatusCode.Conflict, (await PostAsync(CreateBody(), key: Guid.NewGuid().ToString())).StatusCode);
        Assert.Single(_app.Pac.Requests);
    }

    [Fact]
    public async Task Unanswered_invoice_is_sent_again_unchanged()
    {
        _app.Pac.Answers.Enqueue(new StampingResult.Unknown("timeout"));
        // An error with the account on the retry doesn't prove that the first attempt failed.
        _app.Pac.Answers.Enqueue(new StampingResult.Refused("630"));

        var first = await PostAsync(CreateBody());
        Assert.Equal(HttpStatusCode.Accepted, first.StatusCode);
        Assert.Equal("Submitted", (string?)(await ReadAsync(first))["status"]);
        Assert.Equal(HttpStatusCode.Accepted, (await PostAsync(CreateBody())).StatusCode);
        Assert.Equal(StampingStatus.Submitted, (await FindAsync()).Status);
        Assert.Equal(HttpStatusCode.Created, (await PostAsync(CreateBody())).StatusCode);

        Assert.Equal(3, _app.Pac.Requests.Count);
        Assert.Single(_app.Pac.Requests.Select(Convert.ToBase64String).Distinct());
    }

    [Fact]
    public async Task Invoice_that_was_not_stamped_can_be_tried_again()
    {
        _app.Pac.Answers.Enqueue(new StampingResult.Refused("630"));
        _app.Pac.Answers.Enqueue(new StampingResult.Rejected("302: seal"));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await PostAsync(CreateBody())).StatusCode);

        var rejected = await PostAsync(CreateBody());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, rejected.StatusCode);
        Assert.Equal("302: seal", (string?)(await ReadAsync(rejected))["detail"]);
        Assert.Equal(StampingStatus.Rejected, (await FindAsync()).Status);

        Assert.Equal(HttpStatusCode.Created, (await PostAsync(CreateBody())).StatusCode);
    }

    [Theory]
    [InlineData("paymentMethod", "\"XXX\"")]
    [InlineData("paymentForm", "\"99\"")]
    [InlineData("currency", "\"JPY\"")]
    [InlineData("exchangeRate", "20")]
    [InlineData("date", "\"2026-12-30T10:00:00Z\"")]
    [InlineData("placeOfIssue", "\"1\"")]
    [InlineData("items", "[]")]
    [InlineData("items", "[null]")]
    [InlineData("issuer", "null")]
    [InlineData("relatedInvoices", "[null]")]
    [InlineData("relatedInvoices", """[{ "type": "04", "uuids": [] }]""")]
    [InlineData("relatedInvoices", """[{ "type": "01", "uuids": ["5fb2822e-396d-4725-8521-cdc4bdd20ccf"] }]""")]
    [InlineData("relatedInvoices", """[{ "type": "04", "uuids": ["00000000-0000-0000-0000-000000000000"] }]""")]
    [InlineData("relatedInvoices",
        """[{ "type": "04", "uuids": ["5fb2822e-396d-4725-8521-cdc4bdd20ccf", "5FB2822E-396D-4725-8521-CDC4BDD20CCF"] }]""")]
    public async Task Invalid_data_is_not_sent_to_the_pac(string field, string value)
    {
        var body = CreateBody();
        body[field] = JsonNode.Parse(value);

        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(body)).StatusCode);
        Assert.Empty(_app.Pac.Requests);
    }

    [Theory]
    [InlineData("quantity", "0")]
    [InlineData("quantity", "1.1234567")]
    [InlineData("unitPrice", "-1")]
    [InlineData("discount", "100.01")]
    [InlineData("discount", "0.001")]
    [InlineData("taxObject", "\"01\"")]
    [InlineData("transferredTaxes", "[]")]
    [InlineData("transferredTaxes", """[{ "tax": "999", "rate": 0.16 }]""")]
    [InlineData("transferredTaxes", """[{ "tax": "002", "rate": -1 }]""")]
    [InlineData("transferredTaxes", "[null]")]
    [InlineData("description", "\"\"")]
    [InlineData("description", "\"a|b\"")]
    [InlineData("description", "\"\\u0001\"")]
    public async Task Invalid_items_are_not_sent_to_the_pac(string field, string value)
    {
        var body = CreateBody();
        body["items"]![0]![field] = JsonNode.Parse(value);

        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(body)).StatusCode);
        Assert.Empty(_app.Pac.Requests);
    }

    [Fact]
    public async Task Issuer_needs_a_csd()
    {
        var body = CreateBody();
        body["issuer"]!["rfc"] = "AAA010101AAA";

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await PostAsync(body)).StatusCode);
    }

    [Fact]
    public async Task Idempotency_key_is_required()
    {
        var response = await _client.PostAsJsonAsync("/invoices/income", CreateBody(), Token);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Token_must_be_for_this_api_and_have_the_scope()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await PostAsync(CreateBody(), _app.CreateClient())).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await PostAsync(CreateBody(), _app.CreateClientWithScope("cfdi.issue", audience: "other-api"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await PostAsync(CreateBody(), _app.CreateClientWithScope("cfdi.issue.other"))).StatusCode);
        Assert.Empty(_app.Pac.Requests);
    }

    // The folio makes the invoice of each test different.
    private JsonObject CreateBody()
    {
        var body = CreateSample();
        body["folio"] = _key;
        return body;
    }

    internal static JsonObject CreateSample() => JsonNode.Parse("""
        {
          "series": "F",
          "folio": "1",
          "date": "2026-12-30T10:00:00",
          "placeOfIssue": "42501",
          "paymentForm": "03",
          "paymentMethod": "PUE",
          "issuer": { "rfc": "EKU9003173C9", "name": "ESCUELA KEMPER URGATE", "taxRegime": "601" },
          "receiver": {
            "rfc": "URE180429TM6",
            "name": "UNIVERSIDAD ROBOTICA ESPAÑOLA",
            "postalCode": "86991",
            "taxRegime": "601",
            "cfdiUse": "G03"
          },
          "items": [
            {
              "productCode": "01010101",
              "quantity": 1,
              "unitCode": "H87",
              "description": "Producto de prueba",
              "unitPrice": 100,
              "taxObject": "02",
              "transferredTaxes": [{ "tax": "002", "rate": 0.16 }]
            }
          ]
        }
        """)!.AsObject();

    private async Task<HttpResponseMessage> PostAsync(JsonObject body, HttpClient? client = null, string? key = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/invoices/income") { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", key ?? _key);
        return await (client ?? _client).SendAsync(request, Token);
    }

    private static async Task<JsonNode> ReadAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonNode>(Token))!;

    private Task<Invoice> FindAsync() =>
        _app.WithDatabaseAsync(database => database.Invoices.SingleAsync(i => i.IdempotencyKey == _key, Token));
}
