using System.Globalization;
using System.Net.Http.Headers;
using System.Security;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Lunair.Cfdi.Service.Domain.Invoices;

namespace Lunair.Cfdi.Service.Infrastructure.TaxAuthority;

/// <summary>
/// Asks the SAT's public service, documented at
/// https://www.sat.gob.mx/minisitio/Factura/documentos/cancelacion/consulta_cfdi.pdf
/// </summary>
public class TaxStatusClient(HttpClient http) : ITaxStatusClient
{
    private static readonly XNamespace Soap = "http://schemas.xmlsoap.org/soap/envelope/";
    private static readonly XNamespace Service = "http://tempuri.org/";

    public async Task<TaxStatus?> GetAsync(Invoice invoice, CancellationToken cancellationToken)
    {
        var envelope = new XElement(Soap + "Envelope",
            new XElement(Soap + "Body",
                new XElement(Service + "Consulta",
                    new XElement(Service + "expresionImpresa", CreateExpression(invoice)))));

        using var content = new ByteArrayContent(Encoding.UTF8.GetBytes(envelope.ToString(SaveOptions.DisableFormatting)));
        content.Headers.ContentType = new MediaTypeHeaderValue("text/xml", "utf-8");
        using var request = new HttpRequestMessage(HttpMethod.Post, (Uri?)null) { Content = content };
        request.Headers.Add("SOAPAction", $"\"{Service}IConsultaCFDIService/Consulta\"");

        try
        {
            using var response = await http.SendAsync(request, cancellationToken);
            return response.IsSuccessStatusCode
                ? Read(await response.Content.ReadAsByteArrayAsync(cancellationToken))
                : null;
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or XmlException
            || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return null;
        }
    }

    // The same data as the QR code of the printed invoice.
    private static string CreateExpression(Invoice invoice)
    {
        using var stream = new MemoryStream(invoice.SealedXml);
        var seal = XDocument.Load(stream).Root!.Attribute("Sello")!.Value;
        var total = invoice.Total.ToString("0.00####", CultureInfo.InvariantCulture);

        // An RFC can contain "&", which also separates the parts of the expression.
        return $"?id={invoice.Uuid}&re={SecurityElement.Escape(invoice.IssuerRfc)}"
            + $"&rr={SecurityElement.Escape(invoice.ReceiverRfc)}&tt={total}&fe={seal[^8..]}";
    }

    private static TaxStatus? Read(byte[] content)
    {
        using var stream = new MemoryStream(content);
        var values = XDocument.Load(stream).Descendants(Service + "ConsultaResult").Elements()
            .ToDictionary(element => element.Name.LocalName, element => element.Value);

        return values.GetValueOrDefault("Estado") is { Length: > 0 } state
            ? new TaxStatus(state, values.GetValueOrDefault("EsCancelable"), values.GetValueOrDefault("EstatusCancelacion"))
            : null;
    }
}
