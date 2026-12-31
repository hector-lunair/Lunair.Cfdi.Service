using System.ComponentModel.DataAnnotations;

namespace Lunair.Cfdi.Service.Domain.Invoices;

/// <summary>
/// The data that every type of invoice has. The service calculates the amounts. Codes are the SAT's, and the PAC checks that
/// they exist.
/// </summary>
public abstract record InvoiceRequest : IValidatableObject
{
    // The amounts are rounded to 2 decimals, so only currencies that use 2 are accepted.
    private static readonly string[] Currencies = ["MXN", "USD", "EUR"];

    public abstract InvoiceType Type { get; }

    /// <summary>The values of TipoRelacion that this type of invoice can have.</summary>
    protected abstract IReadOnlyList<string> RelationTypes { get; }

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

    public virtual IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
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
        else if (RelatedInvoices.Any(related => !RelationTypes.Contains(related.Type)))
        {
            yield return new(
                $"The type of the related invoices must be one of: {string.Join(", ", RelationTypes)}.", [nameof(RelatedInvoices)]);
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
    /// TipoRelacion: 01 (credit note), 02 (debit note), 03 (returned goods), 04 (replaces them), 06 (invoices earlier transfers
    /// of goods) or 07 (applies an advance payment). Each type of invoice accepts only some of them.
    /// </summary>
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
