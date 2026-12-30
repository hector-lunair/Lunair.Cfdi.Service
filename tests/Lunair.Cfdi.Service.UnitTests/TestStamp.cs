using System.Text;
using System.Xml.Linq;

namespace Lunair.Cfdi.Service.UnitTests;

/// <summary>Adds a stamp with the format of a real one, but without a valid SAT seal.</summary>
internal static class TestStamp
{
    private static readonly XNamespace Cfdi = "http://www.sat.gob.mx/cfd/4";
    private static readonly XNamespace Tfd = "http://www.sat.gob.mx/TimbreFiscalDigital";

    public static byte[] AddTo(byte[] sealedXml, Guid uuid)
    {
        using var stream = new MemoryStream(sealedXml);
        var root = XDocument.Load(stream).Root!;
        root.Add(new XElement(Cfdi + "Complemento",
            new XElement(Tfd + "TimbreFiscalDigital",
                new XAttribute("UUID", uuid),
                new XAttribute("FechaTimbrado", "2026-12-30T11:00:00"),
                new XAttribute("SelloCFD", root.Attribute("Sello")!.Value))));

        return Encoding.UTF8.GetBytes(root.ToString(SaveOptions.DisableFormatting));
    }
}
