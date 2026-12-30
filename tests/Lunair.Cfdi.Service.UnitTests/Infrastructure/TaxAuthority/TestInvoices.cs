using Lunair.Cfdi.Service.Infrastructure.TaxAuthority.Cfdi40;

namespace Lunair.Cfdi.Service.UnitTests.Infrastructure.TaxAuthority;

internal static class TestInvoices
{
    public static Comprobante Create() => new()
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
}
