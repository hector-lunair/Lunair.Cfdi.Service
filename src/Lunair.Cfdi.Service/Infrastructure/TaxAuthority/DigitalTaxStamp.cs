using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace Lunair.Cfdi.Service.Infrastructure.TaxAuthority;

/// <summary>The data of the TimbreFiscalDigital that a PAC adds to an invoice.</summary>
public sealed record DigitalTaxStamp(Guid Uuid, DateTimeOffset StampedAt)
{
    private static readonly XNamespace Tfd = "http://www.sat.gob.mx/TimbreFiscalDigital";

    /// <returns>The stamp, or null if the XML isn't the sealed invoice with a stamp.</returns>
    public static DigitalTaxStamp? Read(byte[] stampedXml, byte[] sealedXml)
    {
        try
        {
            var root = Load(stampedXml);
            var stamp = root.Descendants(Tfd + "TimbreFiscalDigital").SingleOrDefault();
            var seal = Load(sealedXml).Attribute("Sello")?.Value;
            if (seal is null || root.Attribute("Sello")?.Value != seal || stamp?.Attribute("SelloCFD")?.Value != seal)
            {
                return null;
            }

            return Guid.TryParse(stamp.Attribute("UUID")?.Value, out var uuid)
                && DateTime.TryParseExact(
                    stamp.Attribute("FechaTimbrado")?.Value, "yyyy-MM-ddTHH:mm:ss",
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out var stampedAt)
                ? new DigitalTaxStamp(uuid, MexicoTime.ToUtc(stampedAt))
                : null;
        }
        catch (Exception exception) when (exception is XmlException or InvalidOperationException)
        {
            return null;
        }
    }

    private static XElement Load(byte[] xml)
    {
        using var stream = new MemoryStream(xml);
        return XDocument.Load(stream).Root!;
    }
}
