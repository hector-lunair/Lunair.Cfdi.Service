using Lunair.Cfdi.Service.Domain.Invoices;

namespace Lunair.Cfdi.Service.Features.Cancellation.CancelInvoice;

public abstract record CancelInvoiceResult
{
    private CancelInvoiceResult()
    {
    }

    public sealed record Cancelled(Invoice Invoice) : CancelInvoiceResult;

    /// <summary>Not confirmed yet. Repeating the request, or checking the status, finds out.</summary>
    public sealed record Requested(Invoice Invoice) : CancelInvoiceResult;

    public sealed record NotFound : CancelInvoiceResult;

    public sealed record Rejected(string Reason) : CancelInvoiceResult;

    public sealed record NoDigitalSeal : CancelInvoiceResult;

    /// <summary>There is another request in progress, or one with a different reason.</summary>
    public sealed record Conflict : CancelInvoiceResult;

    /// <summary>The request wasn't processed, but not because of the invoice.</summary>
    public sealed record PacUnavailable(string Reason) : CancelInvoiceResult;
}
