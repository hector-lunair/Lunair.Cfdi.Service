using System.Net;
using System.Text;
using System.Xml.Linq;
using Lunair.Cfdi.Service.Infrastructure.Pac;
using Microsoft.Extensions.Options;

namespace Lunair.Cfdi.Service.UnitTests.Infrastructure.Pac;

public class SolucionFactibleClientTests
{
    private static readonly XNamespace Service = "http://timbrado.ws.cfdi.solucionfactible.com";
    private static readonly byte[] SealedXml = "<Comprobante Sello=\"abc\" />"u8.ToArray();

    [Fact]
    public async Task Sends_the_credentials_and_the_exact_xml()
    {
        XDocument? sent = null;
        string? action = null;
        await StampAsync(async request =>
        {
            sent = XDocument.Parse(await request.Content!.ReadAsStringAsync());
            action = request.Headers.GetValues("SOAPAction").Single();
            return Answer(200, invoiceStatus: 301);
        });

        var call = sent!.Descendants(Service + "timbrar").Single();
        Assert.Equal("\"urn:timbrar\"", action);
        Assert.Equal("user", call.Element(Service + "usuario")!.Value);
        Assert.Equal("p<&>ss", call.Element(Service + "password")!.Value);
        Assert.Equal(SealedXml, Convert.FromBase64String(call.Element(Service + "cfdi")!.Value));
    }

    [Theory]
    [InlineData(200)]
    [InlineData(307)] // Already stamped: the answer has the original stamp.
    public async Task Returns_the_stamped_xml_as_received(int invoiceStatus)
    {
        var uuid = Guid.NewGuid();
        var stampedXml = TestStamp.AddTo(SealedXml, uuid);

        var result = await StampAsync(Answer(200, invoiceStatus, stampedXml));

        var stamped = Assert.IsType<StampingResult.Stamped>(result);
        Assert.Equal(uuid, stamped.Uuid);
        Assert.Equal(new DateTimeOffset(2026, 12, 30, 17, 0, 0, TimeSpan.Zero), stamped.StampedAt);
        Assert.Equal(stampedXml, stamped.StampedXml);
    }

    [Theory]
    [InlineData(200, 302, typeof(StampingResult.Rejected))]
    [InlineData(200, 401, typeof(StampingResult.Rejected))]
    [InlineData(1402, null, typeof(StampingResult.Rejected))]
    [InlineData(601, null, typeof(StampingResult.Refused))]
    [InlineData(200, 630, typeof(StampingResult.Refused))]
    [InlineData(500, null, typeof(StampingResult.Unknown))]
    [InlineData(200, 307, typeof(StampingResult.Unknown))]
    [InlineData(200, 503, typeof(StampingResult.Unknown))]
    [InlineData(200, 9999, typeof(StampingResult.Unknown))]
    [InlineData(200, null, typeof(StampingResult.Unknown))]
    public async Task Only_documented_codes_count_as_not_stamped(int status, int? invoiceStatus, Type expected) =>
        Assert.IsType(expected, await StampAsync(Answer(status, invoiceStatus)));

    [Fact]
    public async Task Stamp_of_another_invoice_is_not_accepted()
    {
        var other = TestStamp.AddTo("<Comprobante Sello=\"other\" />"u8.ToArray(), Guid.NewGuid());

        Assert.IsType<StampingResult.Unknown>(await StampAsync(Answer(200, 200, other)));
        Assert.IsType<StampingResult.Unknown>(await StampAsync(Answer(200, 200, SealedXml)));
        Assert.IsType<StampingResult.Unknown>(await StampAsync(Answer(200, 200, "not xml"u8.ToArray())));
    }

    [Fact]
    public async Task Answers_that_are_not_from_the_service_are_unknown()
    {
        Assert.IsType<StampingResult.Unknown>(await StampAsync(new HttpResponseMessage(HttpStatusCode.BadGateway)));
        Assert.IsType<StampingResult.Unknown>(
            await StampAsync(new HttpResponseMessage { Content = new StringContent("<html>") }));
    }

    [Fact]
    public async Task Only_a_failed_connection_proves_that_nothing_was_sent()
    {
        Assert.IsType<StampingResult.Refused>(
            await StampAsync(_ => throw new HttpRequestException(HttpRequestError.ConnectionError)));
        Assert.IsType<StampingResult.Unknown>(
            await StampAsync(_ => throw new HttpRequestException(HttpRequestError.ResponseEnded)));
        Assert.IsType<StampingResult.Unknown>(await StampAsync(_ => throw new TaskCanceledException()));
    }

    [Theory]
    [InlineData(200, "201", typeof(CancellationResult.Received))]
    [InlineData(200, "211", typeof(CancellationResult.Received))]
    [InlineData(211, null, typeof(CancellationResult.Received))]
    [InlineData(200, "202", typeof(CancellationResult.Cancelled))]
    [InlineData(200, "204", typeof(CancellationResult.Rejected))]
    [InlineData(200, "213", typeof(CancellationResult.Rejected))]
    [InlineData(200, "205", typeof(CancellationResult.Refused))]
    [InlineData(1802, null, typeof(CancellationResult.Refused))]
    [InlineData(601, null, typeof(CancellationResult.Refused))]
    [InlineData(500, null, typeof(CancellationResult.Unknown))]
    [InlineData(200, null, typeof(CancellationResult.Unknown))]
    public async Task Only_code_202_means_that_the_invoice_is_cancelled(int status, string? taxStatus, Type expected)
    {
        XNamespace data = Service.NamespaceName + "/xsd";
        XElement? sent = null;
        var result = await CancelAsync(async request =>
        {
            Assert.Equal("\"urn:enviarSolicitudCancelacion\"", request.Headers.GetValues("SOAPAction").Single());
            sent = XElement.Parse(await request.Content!.ReadAsStringAsync());
            return Wrap(new XElement(Service + "return",
                new XElement(data + "resultados", new XElement(data + "status", 200), new XElement(data + "statusUUID", taxStatus)),
                new XElement(data + "status", status)));
        });

        Assert.IsType(expected, result);
        Assert.Equal(SealedXml, Convert.FromBase64String(sent!.Descendants(Service + "solicitudCancelacion").Single().Value));
    }

    [Fact]
    public async Task Cancellation_without_an_answer_is_unknown_unless_nothing_was_sent()
    {
        Assert.IsType<CancellationResult.Unknown>(await CancelAsync(_ => throw new TaskCanceledException()));
        Assert.IsType<CancellationResult.Refused>(
            await CancelAsync(_ => throw new HttpRequestException(HttpRequestError.ConnectionError)));
    }

    private static HttpResponseMessage Answer(int status, int? invoiceStatus = null, byte[]? stampedXml = null)
    {
        XNamespace data = Service.NamespaceName + "/xsd";
        var result = new XElement(Service + "return", new XElement(data + "status", status));
        if (invoiceStatus is not null)
        {
            result.Add(new XElement(data + "resultados",
                stampedXml is null ? null : new XElement(data + "cfdiTimbrado", Convert.ToBase64String(stampedXml)),
                new XElement(data + "mensaje", "message"),
                new XElement(data + "status", invoiceStatus)));
        }

        return Wrap(result);
    }

    private static HttpResponseMessage Wrap(XElement result) => new()
    {
        Content = new StringContent(
            new XElement("Envelope", new XElement(Service + "Response", result)).ToString(), Encoding.UTF8, "text/xml"),
    };

    private static Task<StampingResult> StampAsync(HttpResponseMessage answer) => StampAsync(_ => Task.FromResult(answer));

    private static Task<StampingResult> StampAsync(Func<HttpRequestMessage, Task<HttpResponseMessage>> answer) =>
        UseAsync(answer, pac => pac.StampAsync(SealedXml, TestContext.Current.CancellationToken));

    private static Task<CancellationResult> CancelAsync(Func<HttpRequestMessage, Task<HttpResponseMessage>> answer) =>
        UseAsync(answer, pac => pac.CancelAsync(SealedXml, TestContext.Current.CancellationToken));

    private static async Task<T> UseAsync<T>(
        Func<HttpRequestMessage, Task<HttpResponseMessage>> answer, Func<SolucionFactibleClient, Task<T>> action)
    {
        using var http = new HttpClient(new StubHandler(answer));
        return await action(new SolucionFactibleClient(http, Options.Create(new SolucionFactibleOptions
        {
            Url = "https://pac.invalid/",
            Username = "user",
            Password = "p<&>ss",
        })));
    }
}
