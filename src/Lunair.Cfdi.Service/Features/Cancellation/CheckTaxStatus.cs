using Lunair.Cfdi.Service.Infrastructure.Persistence;
using Lunair.Cfdi.Service.Infrastructure.TaxAuthority;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Lunair.Cfdi.Service.Features.Cancellation;

/// <summary>Asks the SAT for the status of an invoice and saves the result of its cancellation.</summary>
public static class CheckTaxStatus
{
    public static void MapCheckTaxStatus(this IEndpointRouteBuilder app) => app.MapGet("/{uuid:guid}/tax-status", HandleAsync);

    private static async Task<Results<Ok<Response>, NotFound, ProblemHttpResult>> HandleAsync(
        Guid uuid, CfdiDbContext database, ITaxStatusClient taxAuthority, TimeProvider clock, CancellationToken cancellationToken)
    {
        var invoice = await database.Invoices.SingleOrDefaultAsync(i => i.Uuid == uuid, cancellationToken);
        if (invoice is null)
        {
            return TypedResults.NotFound();
        }

        if (await taxAuthority.GetAsync(invoice, cancellationToken) is not { } status)
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status503ServiceUnavailable, title: "The SAT's service isn't available.");
        }

        if (status.IsCancelled)
        {
            invoice.ConfirmCancellation(clock.GetUtcNow());
        }
        else if (status.IsCancellationRejected && invoice.IsCancellationPending)
        {
            invoice.RejectCancellation(status.CancellationState!);
        }

        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Another request changed the invoice first. The next check will see the SAT's answer again.
            await database.Entry(invoice).ReloadAsync(cancellationToken);
        }

        return TypedResults.Ok(new Response(
            uuid, status.State, status.Cancellable, status.CancellationState, invoice.Cancellation?.Status.ToString()));
    }

    /// <param name="Uuid">The folio fiscal.</param>
    /// <param name="State">The SAT's Estado: Vigente, Cancelado or No Encontrado (it can take a while after stamping).</param>
    /// <param name="Cancellable">The SAT's EsCancelable, which says if the recipient has to accept the cancellation.</param>
    /// <param name="CancellationState">The SAT's EstatusCancelacion.</param>
    /// <param name="CancellationStatus">What this service saved: Requested, Cancelled, Rejected or null.</param>
    public sealed record Response(
        Guid Uuid, string State, string? Cancellable, string? CancellationState, string? CancellationStatus);
}
