using System.ComponentModel.DataAnnotations;

namespace Lunair.Cfdi.Service.Features.Stamping.IssueIncomeInvoice;

/// <summary>
/// The data of an income invoice. The service calculates the amounts. Codes are the SAT's, and the PAC checks that they exist.
/// </summary>
public sealed record IssueIncomeInvoiceCommand : IValidatableObject
{
    // The amounts are rounded to 2 decimals, so only currencies that use 2 are accepted.
    private static readonly string[] Currencies = ["MXN", "USD", "EUR"];

    public string? Series { get; init; }

    public string? Folio { get; init; }

    /// <summary>
    /// The local time at the place of issue, without an offset. By default, the current time in central Mexico.
    /// </summary>
    public DateTime? Date { get; init; }

    /// <summary>LugarExpedicion: a postal code.</summary>
    [RegularExpression(Formats.PostalCode)]
    public required string PlaceOfIssue { get; init; }

    /// <summary>FormaPago, such as 03 for a bank transfer.</summary>
    public required string PaymentForm { get; init; }

    /// <summary>MetodoPago: PUE (paid at once) or PPD (paid later or in parts).</summary>
    [AllowedValues("PUE", "PPD")]
    public required string PaymentMethod { get; init; }

    public string Currency { get; init; } = "MXN";

    /// <summary>TipoCambio: pesos per unit of the currency. Only for foreign currencies.</summary>
    public decimal? ExchangeRate { get; init; }

    public required InvoiceIssuer Issuer { get; init; }

    public required InvoiceReceiver Receiver { get; init; }

    /// <summary>CfdiRelacionados: earlier CFDIs that this one refers to, such as the invoice that it replaces.</summary>
    public IReadOnlyList<RelatedInvoices> RelatedInvoices { get; init; } = [];

    [MinLength(1)]
    public required IReadOnlyList<InvoiceItem> Items { get; init; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!Currencies.Contains(Currency))
        {
            yield return new($"The currency must be one of: {string.Join(", ", Currencies)}.", [nameof(Currency)]);
        }

        if (Currency == "MXN" ? ExchangeRate is not null : ExchangeRate is not > 0)
        {
            yield return new("The exchange rate is required for foreign currencies, and only for them.", [nameof(ExchangeRate)]);
        }

        if ((PaymentMethod == "PPD") != (PaymentForm == "99"))
        {
            yield return new("The payment form must be 99 when the payment method is PPD, and only then.", [nameof(PaymentForm)]);
        }

        if (Items.Any(item => item is null))
        {
            yield return new("The items can't be null.", [nameof(Items)]);
        }

        if (RelatedInvoices.Any(related => related is null))
        {
            yield return new("The related invoices can't be null.", [nameof(RelatedInvoices)]);
        }

        if (Date is { Kind: not DateTimeKind.Unspecified })
        {
            yield return new("The date must be a local time without an offset.", [nameof(Date)]);
        }
    }
}

internal static class Formats
{
    public const string Rfc = "[A-ZÑ&]{3,4}[0-9]{6}[A-Z0-9]{3}";

    // The schema doesn't check it, because it's a catalog.
    public const string PostalCode = "[0-9]{5}";
}

public sealed record InvoiceIssuer
{
    [RegularExpression(Formats.Rfc)]
    public required string Rfc { get; init; }

    /// <summary>Exactly as registered with the SAT, without the type of company (such as "SA DE CV").</summary>
    public required string Name { get; init; }

    public required string TaxRegime { get; init; }
}

public sealed record InvoiceReceiver
{
    [RegularExpression(Formats.Rfc)]
    public required string Rfc { get; init; }

    /// <summary>Exactly as registered with the SAT, without the type of company (such as "SA DE CV").</summary>
    public required string Name { get; init; }

    [RegularExpression(Formats.PostalCode)]
    public required string PostalCode { get; init; }

    public required string TaxRegime { get; init; }

    /// <summary>UsoCFDI, such as G03 for general expenses.</summary>
    public required string CfdiUse { get; init; }
}

public sealed record RelatedInvoices : IValidatableObject
{
    /// <summary>
    /// TipoRelacion: 02 (debit note), 04 (replaces them), 06 (invoices earlier transfers of goods) or 07 (applies an advance payment).
    /// The SAT's other types are for credit notes, returns and transfers, which aren't income invoices.
    /// </summary>
    [AllowedValues("02", "04", "06", "07")]
    public required string Type { get; init; }

    /// <summary>The folios fiscales. They can be from invoices that this service didn't issue.</summary>
    [MinLength(1)]
    public required IReadOnlyList<Guid> Uuids { get; init; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Uuids.Contains(Guid.Empty) || Uuids.Distinct().Count() != Uuids.Count)
        {
            yield return new("The UUIDs can't be empty or repeated.", [nameof(Uuids)]);
        }
    }
}

public sealed record InvoiceItem : IValidatableObject
{
    // Keeps the product of quantity and price inside what a decimal and the schema can hold.
    private const decimal Maximum = 999_999_999m;

    /// <summary>ClaveProdServ.</summary>
    public required string ProductCode { get; init; }

    public string? Sku { get; init; }

    public required decimal Quantity { get; init; }

    /// <summary>ClaveUnidad, such as H87 for a piece.</summary>
    public required string UnitCode { get; init; }

    public required string Description { get; init; }

    /// <summary>The price before taxes.</summary>
    public required decimal UnitPrice { get; init; }

    /// <summary>An amount, not a percentage, for the whole line.</summary>
    public decimal? Discount { get; init; }

    /// <summary>ObjetoImp: 01 if the item isn't subject to taxes, 02 if it is.</summary>
    public required string TaxObject { get; init; }

    public IReadOnlyList<TransferredTax> TransferredTaxes { get; init; } = [];

    public IReadOnlyList<WithheldTax> WithheldTaxes { get; init; } = [];

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Quantity is <= 0 or > Maximum)
        {
            yield return new($"The quantity must be more than 0 and at most {Maximum}.", [nameof(Quantity)]);
        }

        if (UnitPrice is < 0 or > Maximum)
        {
            yield return new($"The unit price must be from 0 to {Maximum}.", [nameof(UnitPrice)]);
        }
        else if (Quantity is > 0 and <= Maximum && (Discount < 0 || Discount > InvoiceXmlMapper.Round(Quantity * UnitPrice)))
        {
            yield return new("The discount must be from 0 to the amount of the line.", [nameof(Discount)]);
        }

        if (Discount is { } discount && decimal.Round(discount, 2) != discount)
        {
            yield return new("The discount can have at most 2 decimals.", [nameof(Discount)]);
        }

        if (TransferredTaxes.Any(tax => tax is null) || WithheldTaxes.Any(tax => tax is null))
        {
            yield return new("The taxes can't be null.", [nameof(TransferredTaxes), nameof(WithheldTaxes)]);
        }

        var hasTaxes = TransferredTaxes.Count + WithheldTaxes.Count > 0;
        if ((TaxObject == "01" && hasTaxes) || (TaxObject == "02" && !hasTaxes))
        {
            yield return new("Tax object 02 needs taxes, and 01 can't have any.", [nameof(TaxObject)]);
        }
    }
}

public sealed record TransferredTax
{
    /// <summary>Impuesto: 002 for IVA, 003 for IEPS.</summary>
    [AllowedValues("002", "003")]
    public required string Tax { get; init; }

    /// <summary>A fraction, such as 0.16. Null if the item is exempt.</summary>
    [Range(0, 10)]
    public decimal? Rate { get; init; }
}

public sealed record WithheldTax
{
    /// <summary>Impuesto: 001 for ISR, 002 for IVA, 003 for IEPS.</summary>
    [AllowedValues("001", "002", "003")]
    public required string Tax { get; init; }

    /// <summary>A fraction, such as 0.0125.</summary>
    [Range(0, 10)]
    public required decimal Rate { get; init; }
}
