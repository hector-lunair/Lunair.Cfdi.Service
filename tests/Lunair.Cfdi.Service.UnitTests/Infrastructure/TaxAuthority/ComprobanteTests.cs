using System.Xml.Linq;
using System.Xml.Serialization;
using Lunair.Cfdi.Service.Infrastructure.TaxAuthority;
using Lunair.Cfdi.Service.Infrastructure.TaxAuthority.Cfdi40;

namespace Lunair.Cfdi.Service.UnitTests.Infrastructure.TaxAuthority;

public class ComprobanteTests
{
    private static readonly XmlSerializer Serializer = new(typeof(Comprobante));

    [Fact]
    public void Serialized_invoice_is_valid_against_the_schema()
    {
        var xml = Serialize(TestInvoices.Create());

        Assert.Empty(XsdSchemaValidator.Validate(xml));
    }

    [Fact]
    public void Validation_reports_a_missing_required_attribute()
    {
        var invoice = TestInvoices.Create();
        invoice.Moneda = null;

        Assert.Contains(XsdSchemaValidator.Validate(Serialize(invoice)), error => error.Contains("Moneda"));
    }

    [Fact]
    public void Optional_amounts_are_only_written_when_set()
    {
        var invoice = TestInvoices.Create();
        Assert.Null(Serialize(invoice).Root!.Attribute("Descuento"));

        invoice.Descuento = 0m;
        Assert.Equal("0", Serialize(invoice).Root!.Attribute("Descuento")?.Value);
    }

    [Fact]
    public void Invoice_keeps_its_content_after_a_round_trip()
    {
        var xml = Serialize(TestInvoices.Create());

        using var reader = xml.CreateReader();
        var copy = (Comprobante)Serializer.Deserialize(reader)!;

        Assert.True(XNode.DeepEquals(xml, Serialize(copy)));
    }

    private static XDocument Serialize(Comprobante invoice)
    {
        var namespaces = new XmlSerializerNamespaces();
        namespaces.Add("cfdi", "http://www.sat.gob.mx/cfd/4");

        var xml = new XDocument();
        using (var writer = xml.CreateWriter())
        {
            Serializer.Serialize(writer, invoice, namespaces);
        }

        return xml;
    }
}
