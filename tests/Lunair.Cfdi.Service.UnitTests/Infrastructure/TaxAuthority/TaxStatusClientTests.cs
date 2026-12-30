using System.Net;
using System.Xml.Linq;
using Lunair.Cfdi.Service.Domain.Invoices;
using Lunair.Cfdi.Service.Infrastructure.TaxAuthority;

namespace Lunair.Cfdi.Service.UnitTests.Infrastructure.TaxAuthority;

public class TaxStatusClientTests
{
    private static readonly Guid Uuid = Guid.NewGuid();

    [Fact]
    public async Task Sends_the_data_of_the_printed_invoice_and_reads_the_status()
    {
        string? expression = null;
        var status = await GetAsync(async request =>
        {
            var body = XDocument.Parse(await request.Content!.ReadAsStringAsync());
            expression = body.Descendants().Single(element => element.Name.LocalName == "expresionImpresa").Value;
            return Answer("Vigente", "Cancelable con aceptación", "En proceso");
        });

        Assert.Equal($"?id={Uuid}&re=A&amp;B010101AAA&rr=URE180429TM6&tt=1160.50&fe=ABCDEF==", expression);
        Assert.Equal(new TaxStatus("Vigente", "Cancelable con aceptación", "En proceso"), status);
        Assert.False(status!.IsCancelled || status.IsCancellationRejected);
    }

    [Fact]
    public async Task Recognizes_the_final_states()
    {
        Assert.True((await GetAsync(Answer("Cancelado", "", "Cancelado sin aceptación")))!.IsCancelled);
        Assert.True((await GetAsync(Answer("Vigente", "", "Solicitud rechazada")))!.IsCancellationRejected);
    }

    [Fact]
    public async Task Failures_have_no_status()
    {
        Assert.Null(await GetAsync(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)));
        Assert.Null(await GetAsync(new HttpResponseMessage { Content = new StringContent("<html>") }));
        Assert.Null(await GetAsync(Answer("", "", "")));
        Assert.Null(await GetAsync(_ => throw new HttpRequestException()));
        Assert.Null(await GetAsync(_ => throw new TaskCanceledException()));
    }

    private static HttpResponseMessage Answer(string state, string cancellable, string cancellation)
    {
        XNamespace service = "http://tempuri.org/";
        XNamespace data = "http://schemas.datacontract.org/2004/07/Sat.Cfdi.Negocio.ConsultaCfdi.Servicio";
        return new HttpResponseMessage
        {
            Content = new StringContent(new XElement(service + "ConsultaResult",
                new XElement(data + "Estado", state),
                new XElement(data + "EsCancelable", cancellable),
                new XElement(data + "EstatusCancelacion", cancellation)).ToString()),
        };
    }

    private static Task<TaxStatus?> GetAsync(HttpResponseMessage answer) => GetAsync(_ => Task.FromResult(answer));

    private static async Task<TaxStatus?> GetAsync(Func<HttpRequestMessage, Task<HttpResponseMessage>> answer)
    {
        var invoice = new Invoice
        {
            Type = InvoiceType.Income,
            IssuerRfc = "A&B010101AAA",
            ReceiverRfc = "URE180429TM6",
            Total = 1160.50m,
            Currency = "MXN",
            CreatedAt = DateTimeOffset.UtcNow,
            SealedXml = "<Comprobante Sello=\"1234567890ABCDEF==\" />"u8.ToArray(),
            IdempotencyKey = "key",
            RequestHash = [1],
        };
        invoice.Submit("test");
        invoice.Stamp(Uuid, [1], DateTimeOffset.UtcNow);

        using var http = new HttpClient(new StubHandler(answer)) { BaseAddress = new Uri("https://sat.invalid/") };
        return await new TaxStatusClient(http).GetAsync(invoice, TestContext.Current.CancellationToken);
    }
}
