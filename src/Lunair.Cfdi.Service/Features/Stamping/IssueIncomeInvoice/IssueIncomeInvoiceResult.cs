using Lunair.Cfdi.Service.Domain.Invoices;

namespace Lunair.Cfdi.Service.Features.Stamping.IssueIncomeInvoice;

public abstract record IssueIncomeInvoiceResult
{
    private IssueIncomeInvoiceResult()
    {
    }

    public sealed record Issued(Invoice Invoice) : IssueIncomeInvoiceResult;

    /// <summary>The PAC may have stamped it. Repeating the request finds out.</summary>
    public sealed record Unconfirmed(Invoice Invoice) : IssueIncomeInvoiceResult;

    public sealed record Invalid(IReadOnlyList<string> Problems) : IssueIncomeInvoiceResult;

    public sealed record Rejected(string Reason) : IssueIncomeInvoiceResult;

    public sealed record NoDigitalSeal : IssueIncomeInvoiceResult;

    public sealed record KeyReused : IssueIncomeInvoiceResult;

    /// <summary>An identical invoice, with the same date and time, has a different key.</summary>
    public sealed record Duplicate : IssueIncomeInvoiceResult;

    public sealed record InProgress : IssueIncomeInvoiceResult;

    /// <summary>The invoice certainly wasn't stamped, but not because of its content.</summary>
    public sealed record PacUnavailable : IssueIncomeInvoiceResult;
}
