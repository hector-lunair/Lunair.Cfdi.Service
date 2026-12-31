using System.Xml.Linq;
using Lunair.Cfdi.Service.Features.Stamping.IssuePaymentComplement;
using Lunair.Cfdi.Service.Infrastructure.TaxAuthority;

namespace Lunair.Cfdi.Service.UnitTests.Features.Stamping;

public class PaymentXmlMapperTests
{
    private static readonly XNamespace Cfdi = "http://www.sat.gob.mx/cfd/4";
    private static readonly XNamespace Pago20 = "http://www.sat.gob.mx/Pagos20";
    private static readonly DateTime Date = new(2026, 12, 30, 10, 0, 0);

    [Fact]
    public void Invoice_has_no_amounts_of_its_own()
    {
        var root = Seal(Payment(116, Invoice(total: 116, paid: 116)));

        Assert.Equal(
            ("P", "XXX", "0", "0"),
            (Read(root, "TipoDeComprobante"), Read(root, "Moneda"), Read(root, "SubTotal"), Read(root, "Total")));
        Assert.Null(root.Attribute("FormaPago"));
        Assert.Null(root.Attribute("MetodoPago"));
        var concept = Assert.Single(root.Descendants(Cfdi + "Concepto"));
        Assert.Equal(("84111506", "Pago", "0"), (Read(concept, "ClaveProdServ"), Read(concept, "Descripcion"), Read(concept, "Importe")));
    }

    [Fact]
    public void Complement_is_declared_in_the_root_and_sealed()
    {
        var root = Seal(Payment(116, Invoice(total: 116, paid: 116)));

        Assert.Equal(Pago20.NamespaceName, (string?)root.Attribute(XNamespace.Xmlns + "pago20"));
        Assert.Contains("http://www.sat.gob.mx/sitio_internet/cfd/Pagos/Pagos20.xsd",
            root.Attributes().Single(a => a.Name.LocalName == "schemaLocation").Value);
        Assert.DoesNotContain(root.Descendants(Pago20 + "Pagos").Attributes(), a => a.IsNamespaceDeclaration);
        Assert.Contains("|2.0|", OriginalStringGenerator.Generate(root.Document!));
        Assert.Contains("|116.00|", OriginalStringGenerator.Generate(root.Document!));
    }

    [Fact]
    public void Partial_payment_covers_the_same_proportion_of_each_tax()
    {
        // The invoice: 1000 + 160 of IVA - 100 of ISR = 1060. Half of it is paid.
        var invoice = Invoice(total: 1060, paid: 530) with
        {
            TransferredTaxes = [new() { Tax = "002", Rate = 0.16m, Base = 1000 }],
            WithheldTaxes = [new() { Tax = "001", Rate = 0.10m, Base = 1000 }],
        };

        var root = Seal(Payment(530, invoice));

        var paid = root.Descendants(Pago20 + "DoctoRelacionado").Single();
        Assert.Equal(("1060.00", "530.00", "530.00"),
            (Read(paid, "ImpSaldoAnt"), Read(paid, "ImpPagado"), Read(paid, "ImpSaldoInsoluto")));
        var transferred = root.Descendants(Pago20 + "TrasladoDR").Single();
        Assert.Equal(("500.000000", "0.160000", "80.000000"),
            (Read(transferred, "BaseDR"), Read(transferred, "TasaOCuotaDR"), Read(transferred, "ImporteDR")));
        Assert.Equal("50.000000", Read(root.Descendants(Pago20 + "RetencionP").Single(), "ImporteP"));
        var totals = root.Descendants(Pago20 + "Totales").Single();
        Assert.Equal(("500.00", "80.00", "50.00", "530.00"),
            (Read(totals, "TotalTrasladosBaseIVA16"), Read(totals, "TotalTrasladosImpuestoIVA16"),
                Read(totals, "TotalRetencionesISR"), Read(totals, "MontoTotalPagos")));
        Assert.Equal(4, totals.Attributes().Count());
    }

    [Fact]
    public void Taxes_are_grouped_and_exempt_ones_have_no_amount()
    {
        var first = Invoice(total: 316, paid: 316) with
        {
            TransferredTaxes =
            [
                new() { Tax = "002", Rate = 0.16m, Base = 100 },
                new() { Tax = "002", Rate = 0, Base = 100 },
                new() { Tax = "002", Base = 100 },
            ],
        };

        var root = Seal(Payment(432, first, Invoice(total: 116, paid: 116)));

        var taxes = root.Descendants(Pago20 + "TrasladoP").ToList();
        Assert.Equal(["200.000000", "100.000000", "100.000000"], taxes.Select(t => Read(t, "BaseP")));
        Assert.Equal(["32.000000", "0.000000", null], taxes.Select(t => Read(t, "ImporteP")));
        var totals = root.Descendants(Pago20 + "Totales").Single();
        Assert.Equal(("0.00", "100.00"), (Read(totals, "TotalTrasladosImpuestoIVA0"), Read(totals, "TotalTrasladosBaseIVAExento")));
    }

    [Fact]
    public void Amounts_are_converted_to_the_currency_of_the_payment_and_to_pesos()
    {
        // 100 USD at 20 pesos pay an invoice of 2000 pesos.
        var payment = Payment(100, Invoice(total: 2000, paid: 2000, taxBase: 1724.14m) with { Equivalence = 20 })
            with { Currency = "USD", ExchangeRate = 20 };

        var root = Seal(payment);

        Assert.Equal("86.207000", Read(root.Descendants(Pago20 + "TrasladoP").Single(), "BaseP"));
        var totals = root.Descendants(Pago20 + "Totales").Single();
        Assert.Equal(("1724.14", "275.86", "2000.00"),
            (Read(totals, "TotalTrasladosBaseIVA16"), Read(totals, "TotalTrasladosImpuestoIVA16"), Read(totals, "MontoTotalPagos")));
    }

    [Fact]
    public void Invoices_that_are_not_subject_to_taxes_leave_them_out()
    {
        var root = Seal(Payment(100, Invoice(total: 100, paid: 100) with { TaxObject = "01", TransferredTaxes = [] }));

        Assert.Empty(root.Descendants(Pago20 + "ImpuestosDR"));
        Assert.Empty(root.Descendants(Pago20 + "ImpuestosP"));
        Assert.Equal("MontoTotalPagos", Assert.Single(root.Descendants(Pago20 + "Totales").Single().Attributes()).Name.LocalName);
    }

    // Every test also checks the result against the SAT's schemas.
    private static XElement Seal(params ReceivedPayment[] payments)
    {
        var command = new IssuePaymentComplementCommand
        {
            PlaceOfIssue = "42501",
            Issuer = new() { Rfc = "EKU9003173C9", Name = "ESCUELA KEMPER URGATE", TaxRegime = "601" },
            Receiver = new()
            {
                Rfc = "URE180429TM6", Name = "UNIVERSIDAD ROBOTICA ESPAÑOLA", PostalCode = "86991", TaxRegime = "601", CfdiUse = "CP01",
            },
            Payments = payments,
        };

        using var signer = TestCertificate.OpenSigner();
        var xml = InvoiceSealer.Seal(PaymentXmlMapper.Map(command, Date), signer);
        Assert.Empty(XsdSchemaValidator.Validate(xml));

        return xml.Root!;
    }

    private static ReceivedPayment Payment(decimal amount, params PaidInvoice[] invoices) =>
        new() { Date = Date, PaymentForm = "03", Amount = amount, Invoices = invoices };

    private static PaidInvoice Invoice(decimal total, decimal paid, decimal taxBase = 100) => new()
    {
        Uuid = Guid.NewGuid(),
        Installment = 1,
        Total = total,
        PreviousBalance = total,
        AmountPaid = paid,
        TaxObject = "02",
        TransferredTaxes = [new() { Tax = "002", Rate = 0.16m, Base = taxBase }],
    };

    private static string? Read(XElement element, string attribute) => (string?)element.Attribute(attribute);
}
