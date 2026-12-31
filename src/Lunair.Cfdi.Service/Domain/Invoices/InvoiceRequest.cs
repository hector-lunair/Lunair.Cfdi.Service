using System.ComponentModel.DataAnnotations;

namespace Lunair.Cfdi.Service.Domain.Invoices;

/// <summary>
/// The data that every type of invoice has. The service calculates the amounts. Codes are the SAT's, and the PAC checks that
/// they exist.
/// </summary>
public abstract record InvoiceRequest : IValidatableObject
{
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

    public required InvoiceIssuer Issuer { get; init; }

    public required InvoiceReceiver Receiver { get; init; }

    /// <summary>CfdiRelacionados: earlier CFDIs that this one refers to, such as the invoice that it replaces.</summary>
    public IReadOnlyList<RelatedInvoices> RelatedInvoices { get; init; } = [];

    public virtual IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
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

    /// <summary>UsoCFDI, such as G03 for general expenses. Always CP01 in payment complements.</summary>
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
