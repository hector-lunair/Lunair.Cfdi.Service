using Lunair.Cfdi.Service.Domain.Invoices;
using Lunair.Cfdi.Service.Infrastructure.TaxAuthority.Cfdi40;

namespace Lunair.Cfdi.Service.Infrastructure.TaxAuthority;

/// <summary>Turns the request into the SAT's classes and calculates the amounts.</summary>
public static class InvoiceXmlMapper
{
    private const string Rate = "Tasa";
    private const string Exempt = "Exento";

    public static Comprobante Map(ItemizedInvoiceRequest request, DateTime date)
    {
        var invoice = MapCommonData(request, date);
        invoice.FormaPago = request.PaymentForm;
        invoice.MetodoPago = request.PaymentMethod;
        invoice.Moneda = request.Currency;
        invoice.TipoCambio = request.ExchangeRate;

        foreach (var item in request.Items)
        {
            invoice.Conceptos.Add(MapItem(item));
        }

        SetTotals(invoice);
        return invoice;
    }

    /// <summary>Maps what every type of invoice has.</summary>
    public static Comprobante MapCommonData(InvoiceRequest request, DateTime date)
    {
        var invoice = new Comprobante
        {
            Serie = request.Series,
            Folio = request.Folio,
            Fecha = date,
            TipoDeComprobante = GetTypeCode(request.Type),
            Exportacion = "01",
            LugarExpedicion = request.PlaceOfIssue,
            Emisor = new()
            {
                Rfc = request.Issuer.Rfc,
                Nombre = request.Issuer.Name,
                RegimenFiscal = request.Issuer.TaxRegime,
            },
            Receptor = new()
            {
                Rfc = request.Receiver.Rfc,
                Nombre = request.Receiver.Name,
                DomicilioFiscalReceptor = request.Receiver.PostalCode,
                RegimenFiscalReceptor = request.Receiver.TaxRegime,
                UsoCfdi = request.Receiver.CfdiUse,
            },
        };

        foreach (var related in request.RelatedInvoices)
        {
            invoice.CfdiRelacionados.Add(MapRelated(related));
        }

        return invoice;
    }

    private static string GetTypeCode(InvoiceType type) => type switch
    {
        InvoiceType.Income => "I",
        InvoiceType.Expense => "E",
        InvoiceType.Payment => "P",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "This type of invoice can't be issued yet."),
    };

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
        var amount = Money.Round(item.Quantity * item.UnitPrice);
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
            Descuento = item.Discount is { } discount ? Money.Round(discount) : null,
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
                Importe = tax.Rate is { } transferredRate ? Money.Round(taxBase * transferredRate) : null,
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
                Importe = Money.Round(taxBase * tax.Rate),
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
    public static decimal FormatRate(decimal rate) => rate + 0.000000m;
}
