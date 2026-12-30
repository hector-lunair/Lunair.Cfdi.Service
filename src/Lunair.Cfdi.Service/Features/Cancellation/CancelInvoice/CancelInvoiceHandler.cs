using Lunair.Cfdi.Service.Domain.Invoices;
using Lunair.Cfdi.Service.Infrastructure.Pac;
using Lunair.Cfdi.Service.Infrastructure.Persistence;
using Lunair.Cfdi.Service.Infrastructure.TaxAuthority;
using Microsoft.EntityFrameworkCore;

namespace Lunair.Cfdi.Service.Features.Cancellation.CancelInvoice;

public partial class CancelInvoiceHandler(
    CfdiDbContext database,
    DigitalSealStore seals,
    IEnumerable<IPacClient> pacs,
    TimeProvider clock,
    ILogger<CancelInvoiceHandler> logger)
{
    /// <summary>Requests the cancellation. Repeating it is safe, and finds out the result of the first request.</summary>
    public async Task<CancelInvoiceResult> HandleAsync(
        Guid uuid, CancelInvoiceCommand command, CancellationToken cancellationToken)
    {
        var invoice = await database.Invoices.SingleOrDefaultAsync(i => i.Uuid == uuid, cancellationToken);
        if (invoice is null)
        {
            return new CancelInvoiceResult.NotFound();
        }

        if (invoice.Cancellation?.Status == CancellationStatus.Cancelled)
        {
            return new CancelInvoiceResult.Cancelled(invoice);
        }

        var isRetry = invoice.IsCancellationPending;
        if (isRetry && (invoice.Cancellation!.Reason, invoice.Cancellation.ReplacementUuid) != (command.Reason, command.ReplacementUuid))
        {
            return new CancelInvoiceResult.Conflict();
        }

        var now = clock.GetUtcNow();
        using var signer = await seals.OpenSignerAsync(invoice.IssuerRfc, now, cancellationToken);
        if (signer is null)
        {
            return new CancelInvoiceResult.NoDigitalSeal();
        }

        var request = CancellationRequest.Create(
            uuid, command.Reason, command.ReplacementUuid, MexicoTime.FromUtc(now), signer);

        if (!isRetry)
        {
            // Saved before sending it, so that an unanswered request is checked later.
            invoice.RequestCancellation(command.Reason, command.ReplacementUuid, now);
            try
            {
                await database.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                return new CancelInvoiceResult.Conflict();
            }
        }

        return await SendAsync(invoice, request, isRetry);
    }

    // The answer must be saved even if the client disconnects, so nothing here can be cancelled.
    private async Task<CancelInvoiceResult> SendAsync(Invoice invoice, byte[] request, bool isRetry)
    {
        var result = await pacs.Single(p => p.Name == invoice.Pac).CancelAsync(request, CancellationToken.None);
        switch (result)
        {
            case CancellationResult.Cancelled:
                invoice.ConfirmCancellation(clock.GetUtcNow());
                break;
            case CancellationResult.Rejected rejected:
                invoice.RejectCancellation(rejected.Reason);
                break;
            case CancellationResult.Refused refused when !isRetry:
                invoice.RejectCancellation(refused.Reason);
                break;
        }

        LogResult(invoice.Id, invoice.Pac!, result.GetType().Name, invoice.Cancellation!.Status);

        try
        {
            await database.SaveChangesAsync(CancellationToken.None);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Another request for the same invoice saved its answer first.
            return new CancelInvoiceResult.Conflict();
        }

        return result switch
        {
            CancellationResult.Cancelled => new CancelInvoiceResult.Cancelled(invoice),
            CancellationResult.Rejected rejected => new CancelInvoiceResult.Rejected(rejected.Reason),
            CancellationResult.Refused refused when !isRetry => new CancelInvoiceResult.PacUnavailable(refused.Reason),
            _ => new CancelInvoiceResult.Requested(invoice),
        };
    }

    // The PAC's message isn't logged, because it can include the taxpayer's data.
    [LoggerMessage(LogLevel.Information, "PAC {Pac} answered {Result} to cancelling invoice {InvoiceId}, which is now {Status}")]
    private partial void LogResult(Guid invoiceId, string pac, string result, CancellationStatus status);
}
