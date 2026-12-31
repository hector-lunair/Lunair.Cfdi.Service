using System.Xml;
using System.Xml.Linq;
using Lunair.Cfdi.Service.Domain.Invoices;
using Lunair.Cfdi.Service.Infrastructure.TaxAuthority;
using Lunair.Cfdi.Service.Infrastructure.TaxAuthority.Cfdi40;

namespace Lunair.Cfdi.Service.Features.Stamping.IssuePaymentComplement;

/// <summary>
/// Creates the invoice without amounts that the SAT requires, with the payments in its complement (Pagos 2.0).
/// Names ending in DR are in the currency of the paid invoice, and those ending in P in the currency of the payment.
/// </summary>
public static class PaymentXmlMapper
{
    private const string Rate = "Tasa";
    private const string Exempt = "Exento";
    private const string Isr = "001";
    private const string Iva = "002";
    private const string Ieps = "003";

    private static readonly XNamespace Pago20 = InvoiceSealer.PaymentsNamespace;

    public static Comprobante Map(IssuePaymentComplementCommand command, DateTime date)
    {
        var invoice = InvoiceXmlMapper.MapCommonData(command, date);
        invoice.Moneda = "XXX";
        invoice.SubTotal = 0;
        invoice.Total = 0;
        invoice.Conceptos.Add(new()
        {
            ClaveProdServ = "84111506",
            Cantidad = 1,
            ClaveUnidad = "ACT",
            Descripcion = "Pago",
            ValorUnitario = 0,
            Importe = 0,
            ObjetoImp = "01",
        });

        var payments = command.Payments.Select(Calculate).ToList();
        invoice.Complemento = new();
        invoice.Complemento.Any.Add(ToXmlElement(new XElement(Pago20 + "Pagos",
            new XAttribute(XNamespace.Xmlns + "pago20", Pago20),
            new XAttribute("Version", "2.0"),
            CreateTotals(payments),
            payments.Select(CreatePayment))));

        return invoice;
    }

    private static CalculatedPayment Calculate(ReceivedPayment payment)
    {
        var invoices = payment.Invoices.Select(invoice => new CalculatedInvoice(
            invoice,
            invoice.Equivalence ?? 1,
            [.. invoice.TransferredTaxes.Select(t => CalculateTax(invoice, t.Tax, t.Rate, t.Base))],
            [.. invoice.WithheldTaxes.Select(t => CalculateTax(invoice, t.Tax, t.Rate, t.Base))])).ToList();

        return new CalculatedPayment(
            payment,
            payment.ExchangeRate ?? 1,
            invoices,
            [.. invoices.SelectMany(i => i.Transferred.Select(t => t.Divide(i.Equivalence)))
                .GroupBy(t => (t.Code, t.Rate)).Select(Add)],
            [.. invoices.SelectMany(i => i.Withheld.Select(t => t.Divide(i.Equivalence)))
                .GroupBy(t => (t.Code, Rate: (decimal?)null)).Select(Add)]);
    }

    // Each payment covers the same proportion of every tax as of the invoice's total.
    private static Tax CalculateTax(PaidInvoice invoice, string code, decimal? rate, decimal invoiceBase)
    {
        var taxBase = Round(invoiceBase * invoice.AmountPaid / invoice.Total);
        return new Tax(code, rate is { } value ? InvoiceXmlMapper.FormatRate(value) : null, taxBase, Round(taxBase * (rate ?? 0)));
    }

    private static Tax Add(IGrouping<(string Code, decimal? Rate), Tax> taxes) =>
        new(taxes.Key.Code, taxes.Key.Rate, Round(taxes.Sum(t => t.Base)), Round(taxes.Sum(t => t.Amount)));

    // In pesos. The SAT adds up the payments first and rounds afterwards. Totals of taxes that aren't there must be left out.
    private static XElement CreateTotals(IReadOnlyList<CalculatedPayment> payments)
    {
        var transferred = payments.SelectMany(p => p.Transferred.Select(t => t.Multiply(p.ExchangeRate))).ToList();
        var withheld = payments.SelectMany(p => p.Withheld.Select(t => t.Multiply(p.ExchangeRate))).ToList();

        return new XElement(Pago20 + "Totales",
            CreateWithheldTotal("TotalRetencionesIVA", Iva),
            CreateWithheldTotal("TotalRetencionesISR", Isr),
            CreateWithheldTotal("TotalRetencionesIEPS", Ieps),
            CreateIvaTotals("IVA16", 0.16m),
            CreateIvaTotals("IVA8", 0.08m),
            CreateIvaTotals("IVA0", 0m),
            CreateIvaTotals("IVAExento", null),
            new XAttribute("MontoTotalPagos", Money.Round(payments.Sum(p => p.Payment.Amount * p.ExchangeRate))));

        XAttribute? CreateWithheldTotal(string name, string code) =>
            withheld.Where(t => t.Code == code).ToList() is { Count: > 0 } taxes
                ? new XAttribute(name, Money.Round(taxes.Sum(t => t.Amount)))
                : null;

        IEnumerable<XAttribute> CreateIvaTotals(string suffix, decimal? rate)
        {
            var taxes = transferred.Where(t => t.Code == Iva && t.Rate == rate).ToList();
            if (taxes.Count == 0)
            {
                yield break;
            }

            yield return new XAttribute($"TotalTrasladosBase{suffix}", Money.Round(taxes.Sum(t => t.Base)));
            if (rate is not null)
            {
                yield return new XAttribute($"TotalTrasladosImpuesto{suffix}", Money.Round(taxes.Sum(t => t.Amount)));
            }
        }
    }

    private static XElement CreatePayment(CalculatedPayment calculated)
    {
        var payment = calculated.Payment;
        return new XElement(Pago20 + "Pago",
            new XAttribute("FechaPago", payment.Date),
            new XAttribute("FormaDePagoP", payment.PaymentForm),
            new XAttribute("MonedaP", payment.Currency),
            new XAttribute("TipoCambioP", calculated.ExchangeRate),
            new XAttribute("Monto", Money.Round(payment.Amount)),
            CreateOptional("NumOperacion", payment.OperationNumber),
            calculated.Invoices.Select(CreateInvoice),
            CreateTaxes("P", calculated.Transferred, calculated.Withheld, withheldDetails: false));
    }

    private static XElement CreateInvoice(CalculatedInvoice calculated)
    {
        var invoice = calculated.Invoice;
        return new XElement(Pago20 + "DoctoRelacionado",
            new XAttribute("IdDocumento", invoice.Uuid.ToString().ToUpperInvariant()),
            CreateOptional("Serie", invoice.Series),
            CreateOptional("Folio", invoice.Folio),
            new XAttribute("MonedaDR", invoice.Currency),
            new XAttribute("EquivalenciaDR", calculated.Equivalence),
            new XAttribute("NumParcialidad", invoice.Installment),
            new XAttribute("ImpSaldoAnt", Money.Round(invoice.PreviousBalance)),
            new XAttribute("ImpPagado", Money.Round(invoice.AmountPaid)),
            new XAttribute("ImpSaldoInsoluto", Money.Round(invoice.PreviousBalance - invoice.AmountPaid)),
            new XAttribute("ObjetoImpDR", invoice.TaxObject),
            CreateTaxes("DR", calculated.Transferred, calculated.Withheld, withheldDetails: true));
    }

    // Both levels have the same structure, but the summary of a payment only has the amount of each withheld tax.
    private static XElement? CreateTaxes(
        string suffix, IReadOnlyList<Tax> transferred, IReadOnlyList<Tax> withheld, bool withheldDetails)
    {
        return transferred.Count + withheld.Count == 0
            ? null
            : new XElement(Pago20 + $"Impuestos{suffix}",
                CreateGroup("Retencion", "Retenciones", withheld, withheldDetails),
                CreateGroup("Traslado", "Traslados", transferred, details: true));

        XElement? CreateGroup(string name, string groupName, IReadOnlyList<Tax> taxes, bool details) => taxes.Count == 0
            ? null
            : new XElement(Pago20 + $"{groupName}{suffix}", taxes.Select(tax => new XElement(Pago20 + $"{name}{suffix}",
                details ? new XAttribute($"Base{suffix}", tax.Base) : null,
                new XAttribute($"Impuesto{suffix}", tax.Code),
                details ? new XAttribute($"TipoFactor{suffix}", tax.Rate is null ? Exempt : Rate) : null,
                details && tax.Rate is { } rate ? new XAttribute($"TasaOCuota{suffix}", rate) : null,
                details && tax.Rate is null ? null : new XAttribute($"Importe{suffix}", tax.Amount))));
    }

    private static XAttribute? CreateOptional(string name, string? value) => value is null ? null : new XAttribute(name, value);

    private static XmlElement ToXmlElement(XElement element)
    {
        using var reader = element.CreateReader();
        reader.MoveToContent();
        return (XmlElement)new XmlDocument().ReadNode(reader)!;
    }

    // The most decimals that the schema accepts, so that partial payments lose as little as possible.
    private static decimal Round(decimal amount) => decimal.Round(amount, 6, MidpointRounding.AwayFromZero) + 0.000000m;

    /// <param name="Code">The SAT's code of the tax.</param>
    /// <param name="Rate">Null if it is exempt, or in the sum of a withheld tax with several rates.</param>
    /// <param name="Base">The part of the base that is being paid.</param>
    /// <param name="Amount">The part of the tax that is being paid.</param>
    private sealed record Tax(string Code, decimal? Rate, decimal Base, decimal Amount)
    {
        public Tax Multiply(decimal exchangeRate) => this with { Base = Base * exchangeRate, Amount = Amount * exchangeRate };

        public Tax Divide(decimal equivalence) => this with { Base = Base / equivalence, Amount = Amount / equivalence };
    }

    private sealed record CalculatedInvoice(
        PaidInvoice Invoice, decimal Equivalence, IReadOnlyList<Tax> Transferred, IReadOnlyList<Tax> Withheld);

    private sealed record CalculatedPayment(
        ReceivedPayment Payment, decimal ExchangeRate, IReadOnlyList<CalculatedInvoice> Invoices,
        IReadOnlyList<Tax> Transferred, IReadOnlyList<Tax> Withheld);
}
