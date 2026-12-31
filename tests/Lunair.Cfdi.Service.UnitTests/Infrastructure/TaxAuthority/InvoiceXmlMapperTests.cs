using System.Globalization;
using Lunair.Cfdi.Service.Domain.Invoices;
using Lunair.Cfdi.Service.Features.Stamping;
using Lunair.Cfdi.Service.Infrastructure.TaxAuthority;

namespace Lunair.Cfdi.Service.UnitTests.Infrastructure.TaxAuthority;

public class InvoiceXmlMapperTests
{
    private static readonly DateTime Date = new(2026, 12, 30, 10, 0, 0);

    [Fact]
    public void Totals_add_up_the_rounded_amounts_of_each_item()
    {
        // Each line has 0.0528 of tax. Rounding each one gives 0.10, but rounding the sum would give 0.11.
        var item = Item(quantity: 1, price: 0.33m) with { TransferredTaxes = [new() { Tax = "002", Rate = 0.16m }] };

        var invoice = InvoiceXmlMapper.Map(Command(item, item), Date);

        Assert.Equal(0.66m, invoice.SubTotal);
        Assert.Equal(0.10m, invoice.Impuestos.TotalImpuestosTrasladados);
        Assert.Equal(0.66m, Assert.Single(invoice.Impuestos.Traslados).Base);
        Assert.Equal(0.76m, invoice.Total);
    }

    [Fact]
    public void Discounts_and_withheld_taxes_reduce_the_total()
    {
        var item = Item(quantity: 2.5m, price: 400m) with
        {
            Discount = 100,
            TransferredTaxes = [new() { Tax = "002", Rate = 0.16m }],
            WithheldTaxes = [new() { Tax = "001", Rate = 0.10m }, new() { Tax = "002", Rate = 0.106667m }],
        };

        var invoice = InvoiceXmlMapper.Map(Command(item), Date);

        Assert.Equal(1000m, invoice.SubTotal);
        Assert.Equal(100m, invoice.Descuento);
        Assert.Equal(144m, invoice.Impuestos.TotalImpuestosTrasladados);
        Assert.Equal(186m, invoice.Impuestos.TotalImpuestosRetenidos);
        Assert.Equal(858m, invoice.Total);
        Assert.Equal("0.160000", invoice.Impuestos.Traslados[0].TasaOCuota!.Value.ToString(CultureInfo.InvariantCulture));
        AssertValid(invoice);
    }

    [Fact]
    public void Exempt_items_have_no_tax_amount()
    {
        var item = Item(quantity: 1, price: 100) with { TransferredTaxes = [new() { Tax = "002" }] };

        var invoice = InvoiceXmlMapper.Map(Command(item), Date);

        Assert.Null(invoice.Impuestos.TotalImpuestosTrasladados);
        Assert.Null(Assert.Single(invoice.Impuestos.Traslados).Importe);
        Assert.Equal(100m, invoice.Total);
        AssertValid(invoice);
    }

    [Fact]
    public void Items_without_taxes_leave_out_the_taxes()
    {
        var invoice = InvoiceXmlMapper.Map(Command(Item(quantity: 3, price: 9.995m) with { TaxObject = "01" }), Date);

        Assert.Null(invoice.Impuestos);
        Assert.Null(invoice.Descuento);
        Assert.Equal(29.99m, invoice.Total);
        AssertValid(invoice);
    }

    [Fact]
    public void Related_invoices_are_grouped_by_type_and_sealed()
    {
        var replaced = Guid.Parse("5fb2822e-396d-4725-8521-cdc4bdd20ccf");
        var advances = new[] { Guid.NewGuid(), Guid.NewGuid() };
        var command = Command(Item(quantity: 1, price: 100) with { TaxObject = "01" }) with
        {
            RelatedInvoices = [new() { Type = "04", Uuids = [replaced] }, new() { Type = "07", Uuids = advances }],
        };

        var invoice = InvoiceXmlMapper.Map(command, Date);

        Assert.Equal(["04", "07"], invoice.CfdiRelacionados.Select(r => r.TipoRelacion));
        Assert.Equal("5FB2822E-396D-4725-8521-CDC4BDD20CCF", Assert.Single(invoice.CfdiRelacionados[0].CfdiRelacionado).Uuid);
        Assert.Equal(advances, invoice.CfdiRelacionados[1].CfdiRelacionado.Select(r => Guid.Parse(r.Uuid)));
        AssertValid(invoice);
    }

    private static void AssertValid(Lunair.Cfdi.Service.Infrastructure.TaxAuthority.Cfdi40.Comprobante invoice)
    {
        using var signer = TestCertificate.OpenSigner();
        Assert.Empty(XsdSchemaValidator.Validate(InvoiceSealer.Seal(invoice, signer)));
    }

    private static InvoiceItem Item(decimal quantity, decimal price) => new()
    {
        ProductCode = "01010101",
        Quantity = quantity,
        UnitCode = "H87",
        Description = "Producto",
        UnitPrice = price,
        TaxObject = "02",
    };

    private static IssueIncomeInvoice.Command Command(params InvoiceItem[] items) => new()
    {
        PlaceOfIssue = "42501",
        PaymentForm = "03",
        PaymentMethod = "PUE",
        Issuer = new() { Rfc = "EKU9003173C9", Name = "ESCUELA KEMPER URGATE", TaxRegime = "601" },
        Receiver = new()
        {
            Rfc = "URE180429TM6", Name = "UNIVERSIDAD ROBOTICA ESPAÑOLA", PostalCode = "86991", TaxRegime = "601", CfdiUse = "G03",
        },
        Items = items,
    };
}
