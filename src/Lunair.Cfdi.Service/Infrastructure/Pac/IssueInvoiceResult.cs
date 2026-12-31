using Lunair.Cfdi.Service.Domain.Invoices;

namespace Lunair.Cfdi.Service.Infrastructure.Pac;

public abstract record IssueInvoiceResult
{
    private IssueInvoiceResult()
    {
    }

    public sealed record Issued(Invoice Invoice) : IssueInvoiceResult;

    /// <summary>The PAC may have stamped it. Repeating the request finds out.</summary>
    public sealed record Unconfirmed(Invoice Invoice) : IssueInvoiceResult;

    public sealed record Invalid(IReadOnlyList<string> Problems) : IssueInvoiceResult;

    public sealed record Rejected(string Reason) : IssueInvoiceResult;

    public sealed record NoDigitalSeal : IssueInvoiceResult;

    public sealed record KeyReused : IssueInvoiceResult;

    /// <summary>An identical invoice, with the same date and time, has a different key.</summary>
    public sealed record Duplicate : IssueInvoiceResult;

    public sealed record InProgress : IssueInvoiceResult;

    /// <summary>The invoice certainly wasn't stamped, but not because of its content.</summary>
    public sealed record PacUnavailable : IssueInvoiceResult;
}
