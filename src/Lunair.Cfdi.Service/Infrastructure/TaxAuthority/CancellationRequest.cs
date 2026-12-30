using System.Globalization;
using System.Text;
using System.Xml;

namespace Lunair.Cfdi.Service.Infrastructure.TaxAuthority;

/// <summary>Creates the signed request that the SAT needs to cancel an invoice.</summary>
public static class CancellationRequest
{
    private const string Namespace = "http://cancelacfd.sat.gob.mx";

    /// <param name="uuid">The invoice to cancel.</param>
    /// <param name="reason">The SAT's code, from 01 to 04.</param>
    /// <param name="replacementUuid">The invoice that replaces it, only for reason 01.</param>
    /// <param name="date">The local time in central Mexico.</param>
    /// <param name="signer">The CSD of the issuer.</param>
    /// <returns>The bytes to send. Don't change them: the signature would no longer be valid.</returns>
    public static byte[] Create(Guid uuid, string reason, Guid? replacementUuid, DateTime date, DigitalSealSigner signer)
    {
        var document = new XmlDocument { PreserveWhitespace = true };
        var root = document.CreateElement("Cancelacion", Namespace);
        root.SetAttribute("Fecha", date.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture));
        root.SetAttribute("RfcEmisor", signer.Certificate.Rfc);
        document.AppendChild(root);

        var invoice = document.CreateElement("Folio", Namespace);
        invoice.SetAttribute("UUID", Format(uuid));
        invoice.SetAttribute("Motivo", reason);
        if (replacementUuid is { } replacement)
        {
            invoice.SetAttribute("FolioSustitucion", Format(replacement));
        }

        var invoices = document.CreateElement("Folios", Namespace);
        invoices.AppendChild(invoice);
        root.AppendChild(invoices);
        root.AppendChild(signer.SignXml(document));

        return Encoding.UTF8.GetBytes(document.OuterXml);
    }

    private static string Format(Guid uuid) => uuid.ToString().ToUpperInvariant();
}
