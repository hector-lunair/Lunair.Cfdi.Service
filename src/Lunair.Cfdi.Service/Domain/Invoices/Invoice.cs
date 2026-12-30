using System.Security.Cryptography;

namespace Lunair.Cfdi.Service.Domain.Invoices;

/// <summary>A sealed CFDI and the progress of its stamping.</summary>
public class Invoice
{
    public const int MaxIdempotencyKeyLength = 100;

    public Guid Id { get; init; } = Guid.CreateVersion7();

    public required InvoiceType Type { get; init; }

    public required string IssuerRfc { get; init; }

    public required string ReceiverRfc { get; init; }

    public string? Series { get; init; }

    public string? Folio { get; init; }

    public required decimal Total { get; init; }

    public required string Currency { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public required byte[] SealedXml
    {
        get;
        init
        {
            field = value;
            SealedXmlHash = SHA256.HashData(value);
        }
    }

    /// <summary>PACs stamp the same XML only once, so two invoices can't share it.</summary>
    public byte[] SealedXmlHash { get; private set; } = [];

    /// <summary>Chosen by the client. Repeating it for the same issuer continues this invoice instead of issuing another.</summary>
    public required string IdempotencyKey { get; init; }

    /// <summary>Identifies the request, to detect a key that is reused for a different invoice.</summary>
    public required byte[] RequestHash { get; init; }

    public StampingStatus Status { get; private set; } = StampingStatus.Pending;

    /// <summary>The last PAC that the invoice was sent to.</summary>
    public string? Pac { get; private set; }

    public string? RejectionReason { get; private set; }

    /// <summary>The folio fiscal, assigned when stamping.</summary>
    public Guid? Uuid { get; private set; }

    /// <summary>Exactly what the PAC returned. Rewriting it could invalidate the seals.</summary>
    public byte[]? StampedXml { get; private set; }

    public DateTimeOffset? StampedAt { get; private set; }

    /// <summary>Null if nobody asked to cancel it.</summary>
    public InvoiceCancellation? Cancellation { get; private set; }

    public bool IsCancellationPending => Cancellation?.Status == CancellationStatus.Requested;

    /// <summary>Save this before calling the PAC, so an unanswered request is never sent to another one.</summary>
    public void Submit(string pac)
    {
        if (Status is not (StampingStatus.Pending or StampingStatus.Rejected))
        {
            throw new InvalidOperationException($"An invoice that is {Status} can't be sent to a PAC.");
        }

        Status = StampingStatus.Submitted;
        Pac = pac;
        RejectionReason = null;
    }

    public void Stamp(Guid uuid, byte[] stampedXml, DateTimeOffset stampedAt)
    {
        EnsureSubmitted();
        Status = StampingStatus.Stamped;
        Uuid = uuid;
        StampedXml = stampedXml;
        StampedAt = stampedAt;
    }

    /// <summary>Only for a definite rejection. After a timeout, leave the invoice as submitted and find out first.</summary>
    public void Reject(string reason)
    {
        EnsureSubmitted();
        Status = StampingStatus.Rejected;
        RejectionReason = reason;
    }

    /// <summary>Save this before sending the request, so that an unanswered one is checked later.</summary>
    public void RequestCancellation(string reason, Guid? replacementUuid, DateTimeOffset requestedAt)
    {
        if (Status != StampingStatus.Stamped
            || Cancellation?.Status is CancellationStatus.Requested or CancellationStatus.Cancelled)
        {
            throw new InvalidOperationException(
                $"An invoice that is {Cancellation?.Status.ToString() ?? Status.ToString()} can't be cancelled.");
        }

        Cancellation = new InvoiceCancellation
        {
            Status = CancellationStatus.Requested,
            Reason = reason,
            ReplacementUuid = replacementUuid,
            RequestedAt = requestedAt,
        };
    }

    /// <summary>
    /// Only when the SAT says that it is cancelled, not when it receives the request.
    /// The issuer can also cancel it outside this service, so it doesn't need a request.
    /// </summary>
    public void ConfirmCancellation(DateTimeOffset confirmedAt)
    {
        if (Status != StampingStatus.Stamped)
        {
            throw new InvalidOperationException($"An invoice that is {Status} can't be cancelled.");
        }

        Cancellation ??= new InvoiceCancellation();
        if (Cancellation.Status == CancellationStatus.Cancelled)
        {
            return;
        }

        Cancellation.Status = CancellationStatus.Cancelled;
        Cancellation.ConfirmedAt = confirmedAt;
        Cancellation.RejectionReason = null;
    }

    /// <summary>The invoice is still valid, and its cancellation can be requested again.</summary>
    public void RejectCancellation(string reason)
    {
        if (!IsCancellationPending)
        {
            throw new InvalidOperationException("The invoice has no cancellation in progress.");
        }

        Cancellation!.Status = CancellationStatus.Rejected;
        Cancellation.RejectionReason = reason;
    }

    private void EnsureSubmitted()
    {
        if (Status != StampingStatus.Submitted)
        {
            throw new InvalidOperationException($"An invoice that is {Status} isn't waiting for a PAC.");
        }
    }
}
