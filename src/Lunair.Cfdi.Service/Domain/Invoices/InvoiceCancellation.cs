namespace Lunair.Cfdi.Service.Domain.Invoices;

/// <summary>The progress of the cancellation of an invoice. Change it through <see cref="Invoice"/>.</summary>
public class InvoiceCancellation
{
    public CancellationStatus Status { get; internal set; }

    /// <summary>The SAT's code (01 to 04), or null if the invoice was cancelled outside this service.</summary>
    public string? Reason { get; internal init; }

    /// <summary>The invoice that replaces this one. Only for reason 01.</summary>
    public Guid? ReplacementUuid { get; internal init; }

    public DateTimeOffset? RequestedAt { get; internal init; }

    /// <summary>When this service learned that the invoice was cancelled.</summary>
    public DateTimeOffset? ConfirmedAt { get; internal set; }

    public string? RejectionReason { get; internal set; }
}
