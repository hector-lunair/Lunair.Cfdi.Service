using System.ComponentModel.DataAnnotations;
using Lunair.Cfdi.Service.Domain.Invoices;

namespace Lunair.Cfdi.Service.Features.Stamping.IssuePaymentComplement;

public sealed record IssuePaymentComplementCommand : InvoiceRequest
{
    private const string PaymentUse = "CP01";

    public override InvoiceType Type => InvoiceType.Payment;

    /// <summary>One for each payment received. A payment made in several forms counts as several.</summary>
    [MinLength(1)]
    public required IReadOnlyList<ReceivedPayment> Payments { get; init; }

    // A payment complement can only replace another one.
    protected override IReadOnlyList<string> RelationTypes => ["04"];

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var problem in base.Validate(validationContext))
        {
            yield return problem;
        }

        if (Receiver.CfdiUse != PaymentUse)
        {
            yield return new($"The CFDI use of a payment complement must be {PaymentUse}.", [nameof(Receiver)]);
        }

        if (Payments.Any(payment => payment is null))
        {
            yield return new("The payments can't be null.", [nameof(Payments)]);
        }
    }
}

public sealed record ReceivedPayment : IValidatableObject
{
    private const decimal MaximumRate = 1_000_000m;
    private const decimal MinimumEquivalence = 0.000001m;

    /// <summary>FechaPago: when the payment was received, in local time without an offset. If the time isn't known, 12:00:00.</summary>
    public required DateTime Date { get; init; }

    /// <summary>FormaDePagoP, such as 03 for a bank transfer. It can't be 99, because the payment was already made.</summary>
    [DeniedValues("99")]
    public required string PaymentForm { get; init; }

    public string Currency { get; init; } = "MXN";

    /// <summary>TipoCambioP: pesos per unit of the currency. Only for foreign currencies.</summary>
    public decimal? ExchangeRate { get; init; }

    /// <summary>Monto, in the currency of the payment.</summary>
    public required decimal Amount { get; init; }

    /// <summary>NumOperacion: a reference such as the number of the check or the tracking key of the transfer.</summary>
    public string? OperationNumber { get; init; }

    /// <summary>The invoices that it pays, totally or partially.</summary>
    [MinLength(1)]
    public required IReadOnlyList<PaidInvoice> Invoices { get; init; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Date.Kind != DateTimeKind.Unspecified)
        {
            yield return new("The date must be a local time without an offset.", [nameof(Date)]);
        }

        if (!Money.Currencies.Contains(Currency))
        {
            yield return new($"The currency must be one of: {string.Join(", ", Money.Currencies)}.", [nameof(Currency)]);
        }

        if (Currency == "MXN" ? ExchangeRate is not null : ExchangeRate is not (> 0 and <= MaximumRate))
        {
            yield return new("The exchange rate is required for foreign currencies, and only for them.", [nameof(ExchangeRate)]);
        }

        if (!Money.IsPositiveAmount(Amount))
        {
            yield return new("The amount must be more than 0 and have at most 2 decimals.", [nameof(Amount)]);
        }

        if (Invoices.Any(invoice => invoice is null))
        {
            yield return new("The invoices can't be null.", [nameof(Invoices)]);
            yield break;
        }

        if (Invoices.Any(i => i.Currency == Currency ? i.Equivalence is not null : i.Equivalence is not (>= MinimumEquivalence and <= MaximumRate)))
        {
            yield return new(
                "The equivalence is required for invoices in a different currency than the payment, and only for them.",
                [nameof(Invoices)]);
        }

        // With several currencies, the SAT allows a margin for rounding, so the PAC checks it.
        if (Invoices.All(i => i.Currency == Currency && Money.IsPositiveAmount(i.AmountPaid))
            && Invoices.Sum(i => i.AmountPaid) > Amount)
        {
            yield return new("The invoices can't add up to more than the payment.", [nameof(Amount)]);
        }
    }
}

/// <summary>DoctoRelacionado. The amounts are in the currency of the invoice.</summary>
public sealed record PaidInvoice : IValidatableObject
{
    /// <summary>The folio fiscal. The invoice may not be from this service.</summary>
    public required Guid Uuid { get; init; }

    public string? Series { get; init; }

    public string? Folio { get; init; }

    public string Currency { get; init; } = "MXN";

    /// <summary>
    /// EquivalenciaDR: units of the invoice's currency per unit of the payment's, with up to 10 decimals.
    /// Only if they are different.
    /// </summary>
    public decimal? Equivalence { get; init; }

    /// <summary>NumParcialidad: 1 for the first payment of the invoice, 2 for the second and so on.</summary>
    [Range(1, 999)]
    public required int Installment { get; init; }

    /// <summary>The total of the invoice, which tells what part of its taxes is being paid.</summary>
    public required decimal Total { get; init; }

    /// <summary>ImpSaldoAnt: what was owed before this payment. For the first one, the total of the invoice.</summary>
    public required decimal PreviousBalance { get; init; }

    /// <summary>ImpPagado.</summary>
    public required decimal AmountPaid { get; init; }

    /// <summary>ObjetoImp: 01 if the invoice isn't subject to taxes, 02 if it is.</summary>
    public required string TaxObject { get; init; }

    /// <summary>The totals of each transferred tax of the whole invoice, not of this payment.</summary>
    public IReadOnlyList<InvoiceTransferredTax> TransferredTaxes { get; init; } = [];

    /// <summary>The totals of each withheld tax of the whole invoice, not of this payment.</summary>
    public IReadOnlyList<InvoiceWithheldTax> WithheldTaxes { get; init; } = [];

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Uuid == Guid.Empty)
        {
            yield return new("The UUID can't be empty.", [nameof(Uuid)]);
        }

        if (!Money.Currencies.Contains(Currency))
        {
            yield return new($"The currency must be one of: {string.Join(", ", Money.Currencies)}.", [nameof(Currency)]);
        }

        if (!Money.IsPositiveAmount(Total) || !Money.IsPositiveAmount(PreviousBalance) || !Money.IsPositiveAmount(AmountPaid))
        {
            yield return new(
                "The total, the previous balance and the amount paid must be more than 0 and have at most 2 decimals.",
                [nameof(Total), nameof(PreviousBalance), nameof(AmountPaid)]);
        }

        if (AmountPaid > PreviousBalance || PreviousBalance > Total)
        {
            yield return new(
                "The amount paid can't be more than the previous balance, nor the balance more than the total.",
                [nameof(AmountPaid), nameof(PreviousBalance)]);
        }

        if (TransferredTaxes.Any(tax => tax is null) || WithheldTaxes.Any(tax => tax is null))
        {
            yield return new("The taxes can't be null.", [nameof(TransferredTaxes), nameof(WithheldTaxes)]);
        }
        else if (TransferredTaxes.Any(t => !Money.IsPositiveAmount(t.Base)) || WithheldTaxes.Any(t => !Money.IsPositiveAmount(t.Base)))
        {
            yield return new(
                "The base of a tax must be more than 0 and have at most 2 decimals.",
                [nameof(TransferredTaxes), nameof(WithheldTaxes)]);
        }

        if ((TaxObject == "02") != (TransferredTaxes.Count + WithheldTaxes.Count > 0))
        {
            yield return new("Tax object 02 needs taxes, and the others can't have any.", [nameof(TaxObject)]);
        }
    }
}

public sealed record InvoiceTransferredTax
{
    /// <summary>Impuesto: 002 for IVA, 003 for IEPS.</summary>
    [AllowedValues("002", "003")]
    public required string Tax { get; init; }

    /// <summary>A fraction, such as 0.16. Null if it is exempt.</summary>
    [Range(0, 10)]
    public decimal? Rate { get; init; }

    /// <summary>The base of this tax in the whole invoice.</summary>
    public required decimal Base { get; init; }
}

public sealed record InvoiceWithheldTax
{
    /// <summary>Impuesto: 001 for ISR, 002 for IVA, 003 for IEPS.</summary>
    [AllowedValues("001", "002", "003")]
    public required string Tax { get; init; }

    /// <summary>A fraction, such as 0.0125.</summary>
    [Range(0, 10)]
    public required decimal Rate { get; init; }

    /// <summary>The base of this tax in the whole invoice.</summary>
    public required decimal Base { get; init; }
}
