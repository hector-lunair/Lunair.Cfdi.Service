using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Lunair.Cfdi.Service.Infrastructure.TaxAuthority;
using Microsoft.Extensions.Options;

namespace Lunair.Cfdi.Service.Infrastructure.Pac;

/// <summary>
/// Stamps and cancels with Solución Factible's SOAP service. Its codes are documented at
/// https://solucionfactible.com/sfic/capitulos/timbrado/ws-timbrado-timbrar.jsp and
/// https://solucionfactible.com/sfic/capitulos/timbrado/ws-timbrado-cancelar.jsp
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
        var answer = await CallAsync(
            "timbrar", cancellationToken,
            new KeyValuePair<string, string>("cfdi", Convert.ToBase64String(sealedXml)),
            new KeyValuePair<string, string>("zip", "false"));
        if (answer.Content is not { } response || ReadStatus(response) is not { } requestStatus)
        {
            return answer.WasSent
                ? new StampingResult.Unknown(answer.Problem)
                : new StampingResult.Refused(answer.Problem);
        }

        // There is one status for the request and another for the invoice.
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

    public async Task<CancellationResult> CancelAsync(byte[] signedRequest, CancellationToken cancellationToken)
    {
        var answer = await CallAsync(
            "enviarSolicitudCancelacion", cancellationToken,
            new KeyValuePair<string, string>("solicitudCancelacion", Convert.ToBase64String(signedRequest)));
        if (answer.Content is not { } response || ReadStatus(response) is not { } requestStatus)
        {
            return answer.WasSent
                ? new CancellationResult.Unknown(answer.Problem)
                : new CancellationResult.Refused(answer.Problem);
        }

        // The SAT's status of the invoice, when there is one, is more specific than the PAC's.
        var invoice = Child(response, "resultados");
        var invoiceStatus = invoice is null ? null : ReadStatus(invoice, "statusUUID") ?? ReadStatus(invoice);

        return invoiceStatus is { } status && status != Success
            ? ClassifyCancellation(status, invoice!)
            : ClassifyCancellation(requestStatus, response);
    }

    // Sends an operation of the service with the credentials.
    private async Task<Answer> CallAsync(
        string operation, CancellationToken cancellationToken, params KeyValuePair<string, string>[] parameters)
    {
        var envelope = new XElement(Soap + "Envelope",
            new XElement(Soap + "Body",
                new XElement(Service + operation,
                    new XElement(Service + "usuario", options.Value.Username),
                    new XElement(Service + "password", options.Value.Password),
                    parameters.Select(parameter => new XElement(Service + parameter.Key, parameter.Value)))));

        using var content = new ByteArrayContent(Encoding.UTF8.GetBytes(envelope.ToString(SaveOptions.DisableFormatting)));
        content.Headers.ContentType = new MediaTypeHeaderValue("text/xml", "utf-8");
        using var request = new HttpRequestMessage(HttpMethod.Post, options.Value.Url) { Content = content };
        request.Headers.Add("SOAPAction", $"\"urn:{operation}\"");

        try
        {
            using var response = await http.SendAsync(request, cancellationToken);
            return response.IsSuccessStatusCode
                ? new Answer(FindResponse(await response.Content.ReadAsByteArrayAsync(cancellationToken)), "The PAC's answer can't be read.")
                : new Answer(null, $"The PAC answered with HTTP status {(int)response.StatusCode}.");
        }
        catch (HttpRequestException exception) when (exception.HttpRequestError
            is HttpRequestError.NameResolutionError
            or HttpRequestError.ConnectionError
            or HttpRequestError.SecureConnectionError)
        {
            // The connection was never made, so the PAC can't have received anything.
            return new Answer(null, "The PAC can't be reached.", WasSent: false);
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or OperationCanceledException)
        {
            return new Answer(null, "The connection with the PAC ended before it answered.");
        }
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

    // 201 only means that the SAT received the request. The invoice is certainly cancelled only with 202.
    private static CancellationResult ClassifyCancellation(int status, XElement source)
    {
        var reason = $"{status}: {Child(source, "mensaje")?.Value}";
        return status switch
        {
            201 or 211 => new CancellationResult.Received(),
            202 => new CancellationResult.Cancelled(),
            203 or 204 or (>= 206 and <= 209) or 213 or 311 or 312 => new CancellationResult.Rejected(reason),
            // 205: the SAT doesn't have the invoice yet, which can take a while after stamping.
            205 or (>= 300 and <= 310) or (>= 601 and <= 605) or 611 or 620 or 621 or (>= 630 and <= 633) or 640
                or (>= 1701 and <= 1713) or (>= 1801 and <= 1804) => new CancellationResult.Refused(reason),
            _ => new CancellationResult.Unknown(reason),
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

    private static int? ReadStatus(XElement parent, string name = "status") =>
        int.TryParse(Child(parent, name)?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var status)
            ? status
            : null;

    private static XElement? Child(XElement parent, string name) =>
        parent.Elements().FirstOrDefault(element => element.Name.LocalName == name);

    private sealed record Answer(XElement? Content, string Problem, bool WasSent = true);
}
