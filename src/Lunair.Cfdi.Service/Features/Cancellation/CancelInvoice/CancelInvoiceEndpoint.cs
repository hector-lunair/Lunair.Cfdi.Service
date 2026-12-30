using Lunair.Cfdi.Service.Domain.Invoices;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Lunair.Cfdi.Service.Features.Cancellation.CancelInvoice;

public static class CancelInvoiceEndpoint
{
    public static void MapCancelInvoice(this IEndpointRouteBuilder app) =>
        app.MapPost("/{uuid:guid}/cancellation", HandleAsync);

    private static async Task<IResult> HandleAsync(
        Guid uuid, CancelInvoiceCommand command, CancelInvoiceHandler handler, CancellationToken cancellationToken) =>
        await handler.HandleAsync(uuid, command, cancellationToken) switch
        {
            CancelInvoiceResult.Cancelled cancelled => TypedResults.Ok(CancellationResponse.From(cancelled.Invoice)),
            CancelInvoiceResult.Requested requested =>
                TypedResults.Accepted($"/invoices/{uuid}/tax-status", CancellationResponse.From(requested.Invoice)),
            CancelInvoiceResult.NotFound => TypedResults.NotFound(),
            CancelInvoiceResult.Rejected rejected => Problem(
                StatusCodes.Status422UnprocessableEntity, "The cancellation was rejected. The invoice is still valid.", rejected.Reason),
            CancelInvoiceResult.NoDigitalSeal => Problem(
                StatusCodes.Status422UnprocessableEntity, "The issuer has no valid CSD.",
                "Upload a current one to sign the request."),
            CancelInvoiceResult.PacUnavailable unavailable => Problem(
                StatusCodes.Status503ServiceUnavailable, "The cancellation wasn't processed. Try again later.", unavailable.Reason),
            _ => Problem(
                StatusCodes.Status409Conflict, "There is another cancellation request in progress for this invoice.",
                "Check its status first. A request in progress can't change its reason."),
        };

    private static ProblemHttpResult Problem(int statusCode, string title, string detail) =>
        TypedResults.Problem(statusCode: statusCode, title: title, detail: detail);
}

/// <param name="Uuid">The folio fiscal.</param>
/// <param name="Status">Cancelled, or Requested if it isn't confirmed yet.</param>
/// <param name="RequestedAt">When it was requested.</param>
/// <param name="ConfirmedAt">When this service learned that it was cancelled.</param>
public sealed record CancellationResponse(Guid? Uuid, string Status, DateTimeOffset? RequestedAt, DateTimeOffset? ConfirmedAt)
{
    public static CancellationResponse From(Invoice invoice) => new(
        invoice.Uuid, invoice.Cancellation!.Status.ToString(), invoice.Cancellation.RequestedAt, invoice.Cancellation.ConfirmedAt);
}
