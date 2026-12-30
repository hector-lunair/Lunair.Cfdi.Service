namespace Lunair.Cfdi.Service.Domain.Invoices;

/// <summary>A sealed CFDI and the progress of its stamping.</summary>
public class Invoice
{
    public Guid Id { get; init; } = Guid.CreateVersion7();

    public required InvoiceType Type { get; init; }

    public required string IssuerRfc { get; init; }

    public required string ReceiverRfc { get; init; }

    public string? Series { get; init; }

    public string? Folio { get; init; }

    public required decimal Total { get; init; }

    public required string Currency { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public required byte[] SealedXml { get; init; }

    public StampingStatus Status { get; private set; } = StampingStatus.Pending;

    /// <summary>The last PAC that the invoice was sent to.</summary>
    public string? Pac { get; private set; }

    public string? RejectionReason { get; private set; }

    /// <summary>The folio fiscal, assigned when stamping.</summary>
    public Guid? Uuid { get; private set; }

    /// <summary>Exactly what the PAC returned. Rewriting it could invalidate the seals.</summary>
    public byte[]? StampedXml { get; private set; }

    public DateTimeOffset? StampedAt { get; private set; }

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

    private void EnsureSubmitted()
    {
        if (Status != StampingStatus.Submitted)
        {
            throw new InvalidOperationException($"An invoice that is {Status} isn't waiting for a PAC.");
        }
    }
}
