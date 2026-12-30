using System.Xml;
using System.Xml.Linq;
using System.Xml.Schema;
using System.Xml.Serialization;
using Lunair.Cfdi.Service.Infrastructure.TaxAuthority.Cfdi40;

namespace Lunair.Cfdi.Service.UnitTests.Infrastructure.TaxAuthority;

public class ComprobanteTests
{
    private static readonly XmlSerializer Serializer = new(typeof(Comprobante));

    [Fact]
    public void Serialized_invoice_is_valid_against_the_schema()
    {
        var xml = Serialize(CreateInvoice());

        Assert.Empty(Validate(xml));
    }

    [Fact]
    public void Validation_reports_a_missing_required_attribute()
    {
        var invoice = CreateInvoice();
        invoice.Moneda = null;

        Assert.Contains(Validate(Serialize(invoice)), error => error.Contains("Moneda"));
    }

    [Fact]
    public void Optional_amounts_are_only_written_when_set()
    {
        var invoice = CreateInvoice();
        Assert.Null(Serialize(invoice).Root!.Attribute("Descuento"));

        invoice.Descuento = 0m;
        Assert.Equal("0", Serialize(invoice).Root!.Attribute("Descuento")?.Value);
    }

    [Fact]
    public void Invoice_keeps_its_content_after_a_round_trip()
    {
        var xml = Serialize(CreateInvoice());

        using var reader = xml.CreateReader();
        var copy = (Comprobante)Serializer.Deserialize(reader)!;

        Assert.True(XNode.DeepEquals(xml, Serialize(copy)));
    }

    private static Comprobante CreateInvoice() => new()
    {
        Fecha = new DateTime(2026, 12, 29, 10, 30, 0),
        Sello = "c2VsbG8=",
        NoCertificado = "30001000000500003416",
        Certificado = "Y2VydGlmaWNhZG8=",
        FormaPago = "03",
        MetodoPago = "PUE",
        Moneda = "MXN",
        TipoDeComprobante = "I",
        Exportacion = "01",
        LugarExpedicion = "42501",
        SubTotal = 100.00m,
        Total = 116.00m,
        Emisor = new() { Rfc = "EKU9003173C9", Nombre = "ESCUELA KEMPER URGATE", RegimenFiscal = "601" },
        Receptor = new()
        {
            Rfc = "XAXX010101000",
            Nombre = "PUBLICO EN GENERAL",
            DomicilioFiscalReceptor = "42501",
            RegimenFiscalReceptor = "616",
            UsoCfdi = "S01",
        },
        Conceptos =
        {
            new ComprobanteConceptosConcepto
            {
                ClaveProdServ = "01010101",
                Cantidad = 1m,
                ClaveUnidad = "H87",
                Descripcion = "Producto de prueba",
                ValorUnitario = 100.00m,
                Importe = 100.00m,
                ObjetoImp = "02",
                Impuestos = new()
                {
                    Traslados =
                    {
                        new() { Base = 100.00m, Impuesto = "002", TipoFactor = "Tasa", TasaOCuota = 0.160000m, Importe = 16.00m },
                    },
                },
            },
        },
        Impuestos = new()
        {
            TotalImpuestosTrasladados = 16.00m,
            Traslados =
            {
                new() { Base = 100.00m, Impuesto = "002", TipoFactor = "Tasa", TasaOCuota = 0.160000m, Importe = 16.00m },
            },
        },
    };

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

    private static List<string> Validate(XDocument xml)
    {
        var schemas = new XmlSchemaSet { XmlResolver = new XmlUrlResolver() };
        schemas.Add(null, Path.Combine(AppContext.BaseDirectory, "schemas", "cfdv40.xsd"));

        var errors = new List<string>();
        xml.Validate(schemas, (_, e) => errors.Add(e.Message));
        return errors;
    }
}
