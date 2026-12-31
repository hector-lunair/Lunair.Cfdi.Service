using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using Lunair.Cfdi.Service.Domain.Invoices;
using Microsoft.EntityFrameworkCore;

namespace Lunair.Cfdi.Service.IntegrationTests;

/// <summary>Only what differs from income invoices, because both share the rest.</summary>
[Collection("Issue invoices")]
public sealed class IssueExpenseInvoiceTests : IDisposable
{
    private const string Uuid = "5fb2822e-396d-4725-8521-cdc4bdd20ccf";

    private readonly CfdiApp _app;
    private readonly HttpClient _client;
    private readonly string _key = Guid.NewGuid().ToString();

    public IssueExpenseInvoiceTests(CfdiApp app)
    {
        _app = app;
        _client = app.CreateClientWithScope("cfdi.issue");
        app.Pac.Answers.Clear();
        app.Pac.Requests.Clear();
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _client.Dispose();

    [Theory]
    [InlineData("01")]
    [InlineData("03")]
    [InlineData("04")]
    [InlineData("06")]
    [InlineData("07")]
    public async Task Issues_an_expense_invoice(string relationType)
    {
        var response = await PostAsync(CreateBody(relationType));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var saved = await _app.WithDatabaseAsync(
            database => database.Invoices.SingleAsync(i => i.IdempotencyKey == _key, Token));
        Assert.Equal(InvoiceType.Expense, saved.Type);
        Assert.Equal(StampingStatus.Stamped, saved.Status);

        XNamespace cfdi = "http://www.sat.gob.mx/cfd/4";
        var invoice = XDocument.Load(new MemoryStream(_app.Pac.Requests.Single())).Root!;
        Assert.Equal("E", (string?)invoice.Attribute("TipoDeComprobante"));
        var related = invoice.Element(cfdi + "CfdiRelacionados")!;
        Assert.Equal(relationType, (string?)related.Attribute("TipoRelacion"));
        Assert.Equal(Guid.Parse(Uuid), (Guid?)related.Element(cfdi + "CfdiRelacionado")!.Attribute("UUID"));
    }

    [Fact]
    public async Task Discount_on_future_sales_needs_no_related_invoice()
    {
        var body = CreateBody();
        body.Remove("relatedInvoices");
        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(body)).StatusCode);

        body["paymentForm"] = "23";
        Assert.Equal(HttpStatusCode.Created, (await PostAsync(body)).StatusCode);
    }

    [Theory]
    [InlineData("02")]
    [InlineData("05")]
    public async Task Relation_types_of_other_invoices_are_not_sent_to_the_pac(string relationType)
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(CreateBody(relationType))).StatusCode);
        Assert.Empty(_app.Pac.Requests);
    }

    [Fact]
    public async Task Cannot_be_paid_later()
    {
        var body = CreateBody();
        body["paymentMethod"] = "PPD";
        body["paymentForm"] = "99";

        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(body)).StatusCode);
        Assert.Empty(_app.Pac.Requests);
    }

    [Fact]
    public async Task Common_rules_also_apply()
    {
        var body = CreateBody();
        body["placeOfIssue"] = "1";
        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(body)).StatusCode);

        body = CreateBody();
        body["items"]![0]!["quantity"] = 0;
        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(body)).StatusCode);

        Assert.Empty(_app.Pac.Requests);
    }

    [Fact]
    public async Task Key_of_an_income_invoice_cannot_be_reused()
    {
        // Both endpoints accept this body, so only the type tells the requests apart.
        var body = CreateBody("04");
        Assert.Equal(HttpStatusCode.Created, (await PostAsync(body, "/invoices/income")).StatusCode);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await PostAsync(body)).StatusCode);
        Assert.Single(_app.Pac.Requests);
    }

    [Fact]
    public async Task Token_needs_the_scope()
    {
        using var client = _app.CreateClientWithScope("cfdi.read");

        Assert.Equal(HttpStatusCode.Forbidden, (await PostAsync(CreateBody(), client: client)).StatusCode);
    }

    private JsonObject CreateBody(string relationType = "01")
    {
        var body = IssueIncomeInvoiceTests.CreateSample();
        body["folio"] = _key;
        body["receiver"]!["cfdiUse"] = "G02";
        body["relatedInvoices"] = new JsonArray(
            new JsonObject { ["type"] = relationType, ["uuids"] = new JsonArray(Uuid) });
        return body;
    }

    private async Task<HttpResponseMessage> PostAsync(
        JsonObject body, string path = "/invoices/expense", HttpClient? client = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", _key);
        return await (client ?? _client).SendAsync(request, Token);
    }
}
