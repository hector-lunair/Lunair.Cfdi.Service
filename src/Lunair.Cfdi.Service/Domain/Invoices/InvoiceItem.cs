using System.ComponentModel.DataAnnotations;

namespace Lunair.Cfdi.Service.Domain.Invoices;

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
        else if (Quantity is > 0 and <= Maximum && (Discount < 0 || Discount > Money.Round(Quantity * UnitPrice)))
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
