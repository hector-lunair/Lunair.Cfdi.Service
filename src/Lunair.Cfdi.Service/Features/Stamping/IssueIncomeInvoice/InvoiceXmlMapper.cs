using Lunair.Cfdi.Service.Infrastructure.TaxAuthority.Cfdi40;

namespace Lunair.Cfdi.Service.Features.Stamping.IssueIncomeInvoice;

/// <summary>Turns the request into the SAT's classes and calculates the amounts.</summary>
public static class InvoiceXmlMapper
{
    private const string Rate = "Tasa";
    private const string Exempt = "Exento";

    public static Comprobante Map(IssueIncomeInvoiceCommand command, DateTime date)
    {
        var invoice = new Comprobante
        {
            Serie = command.Series,
            Folio = command.Folio,
            Fecha = date,
            FormaPago = command.PaymentForm,
            MetodoPago = command.PaymentMethod,
            Moneda = command.Currency,
            TipoCambio = command.ExchangeRate,
            TipoDeComprobante = "I",
            Exportacion = "01",
            LugarExpedicion = command.PlaceOfIssue,
            Emisor = new()
            {
                Rfc = command.Issuer.Rfc,
                Nombre = command.Issuer.Name,
                RegimenFiscal = command.Issuer.TaxRegime,
            },
            Receptor = new()
            {
                Rfc = command.Receiver.Rfc,
                Nombre = command.Receiver.Name,
                DomicilioFiscalReceptor = command.Receiver.PostalCode,
                RegimenFiscalReceptor = command.Receiver.TaxRegime,
                UsoCfdi = command.Receiver.CfdiUse,
            },
        };

        foreach (var related in command.RelatedInvoices)
        {
            invoice.CfdiRelacionados.Add(MapRelated(related));
        }

        foreach (var item in command.Items)
        {
            invoice.Conceptos.Add(MapItem(item));
        }

        SetTotals(invoice);
        return invoice;
    }

    /// <summary>Rounds an amount and gives it exactly 2 decimals.</summary>
    public static decimal Round(decimal amount) => decimal.Round(amount, 2, MidpointRounding.AwayFromZero) + 0.00m;

    private static ComprobanteCfdiRelacionados MapRelated(RelatedInvoices related)
    {
        var node = new ComprobanteCfdiRelacionados { TipoRelacion = related.Type };
        foreach (var uuid in related.Uuids)
        {
            node.CfdiRelacionado.Add(new() { Uuid = uuid.ToString().ToUpperInvariant() });
        }

        return node;
    }

    private static ComprobanteConceptosConcepto MapItem(InvoiceItem item)
    {
        var amount = Round(item.Quantity * item.UnitPrice);
        var taxBase = amount - (item.Discount ?? 0);
        var concept = new ComprobanteConceptosConcepto
        {
            ClaveProdServ = item.ProductCode,
            NoIdentificacion = item.Sku,
            Cantidad = item.Quantity,
            ClaveUnidad = item.UnitCode,
            Descripcion = item.Description,
            ValorUnitario = item.UnitPrice,
            Importe = amount,
            Descuento = item.Discount is { } discount ? Round(discount) : null,
            ObjetoImp = item.TaxObject,
        };

        if (item.TransferredTaxes.Count + item.WithheldTaxes.Count == 0)
        {
            return concept;
        }

        concept.Impuestos = new();
        foreach (var tax in item.TransferredTaxes)
        {
            concept.Impuestos.Traslados.Add(new()
            {
                Base = taxBase,
                Impuesto = tax.Tax,
                TipoFactor = tax.Rate is null ? Exempt : Rate,
                TasaOCuota = tax.Rate is { } rate ? FormatRate(rate) : null,
                Importe = tax.Rate is { } transferredRate ? Round(taxBase * transferredRate) : null,
            });
        }

        foreach (var tax in item.WithheldTaxes)
        {
            concept.Impuestos.Retenciones.Add(new()
            {
                Base = taxBase,
                Impuesto = tax.Tax,
                TipoFactor = Rate,
                TasaOCuota = FormatRate(tax.Rate),
                Importe = Round(taxBase * tax.Rate),
            });
        }

        return concept;
    }

    // The totals add up the rounded amounts of each item, because the SAT compares them.
    private static void SetTotals(Comprobante invoice)
    {
        var concepts = invoice.Conceptos;
        var transferred = concepts.SelectMany(c => c.Impuestos?.Traslados ?? []).ToList();
        var withheld = concepts.SelectMany(c => c.Impuestos?.Retenciones ?? []).ToList();

        invoice.SubTotal = concepts.Sum(c => c.Importe);
        invoice.Descuento = concepts.Any(c => c.Descuento is not null) ? concepts.Sum(c => c.Descuento ?? 0) : null;
        invoice.Total = invoice.SubTotal - (invoice.Descuento ?? 0)
            + transferred.Sum(t => t.Importe ?? 0) - withheld.Sum(t => t.Importe);

        if (transferred.Count + withheld.Count == 0)
        {
            return;
        }

        invoice.Impuestos = new()
        {
            // An invoice whose taxes are all exempt must not have this total.
            TotalImpuestosTrasladados = transferred.Any(t => t.Importe is not null) ? transferred.Sum(t => t.Importe ?? 0) : null,
            TotalImpuestosRetenidos = withheld.Count > 0 ? withheld.Sum(t => t.Importe) : null,
        };

        foreach (var group in transferred.GroupBy(t => (t.Impuesto, t.TipoFactor, t.TasaOCuota)))
        {
            invoice.Impuestos.Traslados.Add(new()
            {
                Base = group.Sum(t => t.Base),
                Impuesto = group.Key.Impuesto,
                TipoFactor = group.Key.TipoFactor,
                TasaOCuota = group.Key.TasaOCuota,
                Importe = group.Key.TasaOCuota is null ? null : group.Sum(t => t.Importe ?? 0),
            });
        }

        foreach (var group in withheld.GroupBy(t => t.Impuesto))
        {
            invoice.Impuestos.Retenciones.Add(new() { Impuesto = group.Key, Importe = group.Sum(t => t.Importe) });
        }
    }

    // The SAT's catalog writes rates with 6 decimals. Extra decimals are kept, so that the schema reports them.
    private static decimal FormatRate(decimal rate) => rate + 0.000000m;
}
