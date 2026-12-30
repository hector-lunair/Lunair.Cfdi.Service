using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Lunair.Cfdi.Service.Infrastructure.TaxAuthority;
using Microsoft.Extensions.Options;

namespace Lunair.Cfdi.Service.Infrastructure.Pac;

/// <summary>
/// Stamps with Solución Factible's SOAP service. Its codes are documented at
/// https://solucionfactible.com/sfic/capitulos/timbrado/ws-timbrado-timbrar.jsp
/// </summary>
public class SolucionFactibleClient(HttpClient http, IOptions<SolucionFactibleOptions> options) : IPacClient
{
    private const int Success = 200;

    // The documentation says that this code is no longer used, but the service still returns it.
    private const int AlreadyStamped = 307;

    private static readonly XNamespace Soap = "http://schemas.xmlsoap.org/soap/envelope/";
    private static readonly XNamespace Service = "http://timbrado.ws.cfdi.solucionfactible.com";

    public string Name => "SolucionFactible";

    public async Task<StampingResult> StampAsync(byte[] sealedXml, CancellationToken cancellationToken)
    {
        try
        {
            using var request = CreateRequest(sealedXml);
            using var response = await http.SendAsync(request, cancellationToken);
            var content = await response.Content.ReadAsByteArrayAsync(cancellationToken);

            return response.IsSuccessStatusCode
                ? Read(content, sealedXml)
                : new StampingResult.Unknown($"The PAC answered with HTTP status {(int)response.StatusCode}.");
        }
        catch (HttpRequestException exception) when (exception.HttpRequestError
            is HttpRequestError.NameResolutionError
            or HttpRequestError.ConnectionError
            or HttpRequestError.SecureConnectionError)
        {
            // The connection was never made, so the PAC can't have received the invoice.
            return new StampingResult.Refused("The PAC can't be reached.");
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or OperationCanceledException)
        {
            return new StampingResult.Unknown("The connection with the PAC ended before it answered.");
        }
    }

    private HttpRequestMessage CreateRequest(byte[] sealedXml)
    {
        var envelope = new XElement(Soap + "Envelope",
            new XElement(Soap + "Body",
                new XElement(Service + "timbrar",
                    new XElement(Service + "usuario", options.Value.Username),
                    new XElement(Service + "password", options.Value.Password),
                    new XElement(Service + "cfdi", Convert.ToBase64String(sealedXml)),
                    new XElement(Service + "zip", false))));

        var content = new ByteArrayContent(Encoding.UTF8.GetBytes(envelope.ToString(SaveOptions.DisableFormatting)));
        content.Headers.ContentType = new MediaTypeHeaderValue("text/xml", "utf-8");

        var request = new HttpRequestMessage(HttpMethod.Post, options.Value.Url) { Content = content };
        request.Headers.Add("SOAPAction", "\"urn:timbrar\"");
        return request;
    }

    // There is one status for the request and another for the invoice.
    private static StampingResult Read(byte[] content, byte[] sealedXml)
    {
        if (FindResponse(content) is not { } response || ReadStatus(response) is not { } requestStatus)
        {
            return new StampingResult.Unknown("The PAC's answer can't be read.");
        }

        if (requestStatus != Success)
        {
            return Classify(requestStatus, response);
        }

        var invoice = Child(response, "resultados");
        if (invoice is null || ReadStatus(invoice) is not { } invoiceStatus)
        {
            return new StampingResult.Unknown("The PAC's answer has no result for the invoice.");
        }

        return invoiceStatus is Success or AlreadyStamped
            ? ReadStamp(invoice, sealedXml)
            : Classify(invoiceStatus, invoice);
    }

    private static StampingResult ReadStamp(XElement invoice, byte[] sealedXml)
    {
        var encoded = Child(invoice, "cfdiTimbrado")?.Value ?? "";
        var stampedXml = new byte[encoded.Length];
        if (!Convert.TryFromBase64String(encoded, stampedXml, out var length))
        {
            return new StampingResult.Unknown("The PAC reported a stamp, but its XML can't be read.");
        }

        Array.Resize(ref stampedXml, length);
        return DigitalTaxStamp.Read(stampedXml, sealedXml) is { } stamp
            ? new StampingResult.Stamped(stamp.Uuid, stamp.StampedAt, stampedXml)
            : new StampingResult.Unknown("The PAC reported a stamp, but its XML isn't this invoice with a stamp.");
    }

    // Codes that aren't documented, and 5xx errors, may happen after stamping. Don't treat them as a rejection.
    private static StampingResult Classify(int status, XElement source)
    {
        var reason = $"{status}: {Child(source, "mensaje")?.Value}";
        return status switch
        {
            (>= 301 and <= 306) or 308 or (>= 401 and <= 403) or 405 or 611 or 612 or 621 or 1402 =>
                new StampingResult.Rejected(reason),
            (>= 601 and <= 605) or 620 or (>= 630 and <= 633) or 640 => new StampingResult.Refused(reason),
            _ => new StampingResult.Unknown(reason),
        };
    }

    private static XElement? FindResponse(byte[] content)
    {
        try
        {
            using var stream = new MemoryStream(content);
            return XDocument.Load(stream).Descendants(Service + "return").FirstOrDefault();
        }
        catch (XmlException)
        {
            return null;
        }
    }

    private static int? ReadStatus(XElement parent) =>
        int.TryParse(Child(parent, "status")?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var status)
            ? status
            : null;

    private static XElement? Child(XElement parent, string name) =>
        parent.Elements().FirstOrDefault(element => element.Name.LocalName == name);
}
