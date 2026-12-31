using System.ComponentModel.DataAnnotations;

namespace Lunair.Cfdi.Service.Domain.Invoices;

/// <summary>The data of the invoices that have items and amounts of their own: income and expense.</summary>
public abstract record ItemizedInvoiceRequest : InvoiceRequest
{
    /// <summary>FormaPago, such as 03 for a bank transfer.</summary>
    public required string PaymentForm { get; init; }

    /// <summary>MetodoPago: PUE (paid at once) or PPD (paid later or in parts).</summary>
    [AllowedValues("PUE", "PPD")]
    public required string PaymentMethod { get; init; }

    public string Currency { get; init; } = "MXN";

    /// <summary>TipoCambio: pesos per unit of the currency. Only for foreign currencies.</summary>
    public decimal? ExchangeRate { get; init; }

    [MinLength(1)]
    public required IReadOnlyList<InvoiceItem> Items { get; init; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var problem in base.Validate(validationContext))
        {
            yield return problem;
        }

        if (!Money.Currencies.Contains(Currency))
        {
            yield return new($"The currency must be one of: {string.Join(", ", Money.Currencies)}.", [nameof(Currency)]);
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
    }
}
