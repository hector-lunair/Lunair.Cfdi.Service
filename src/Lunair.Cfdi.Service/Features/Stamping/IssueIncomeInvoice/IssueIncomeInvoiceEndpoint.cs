using System.ComponentModel.DataAnnotations;
using Lunair.Cfdi.Service.Domain.Invoices;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Lunair.Cfdi.Service.Features.Stamping.IssueIncomeInvoice;

public static class IssueIncomeInvoiceEndpoint
{
    public static void MapIssueIncomeInvoice(this IEndpointRouteBuilder app) => app.MapPost("/income", HandleAsync);

    private static async Task<IResult> HandleAsync(
        IssueIncomeInvoiceCommand command,
        [FromHeader(Name = "Idempotency-Key"), Required, StringLength(Invoice.MaxIdempotencyKeyLength)] string idempotencyKey,
        IssueIncomeInvoiceHandler handler,
        CancellationToken cancellationToken) =>
        await handler.HandleAsync(command, idempotencyKey, cancellationToken) switch
        {
            IssueIncomeInvoiceResult.Issued issued =>
                TypedResults.Created((string?)null, IssuedInvoice.From(issued.Invoice)),
            IssueIncomeInvoiceResult.Unconfirmed unconfirmed =>
                TypedResults.Accepted((string?)null, IssuedInvoice.From(unconfirmed.Invoice)),
            IssueIncomeInvoiceResult.Invalid invalid => TypedResults.ValidationProblem(
                new Dictionary<string, string[]> { ["cfdi"] = [.. invalid.Problems] },
                detail: "The invoice doesn't follow the SAT's schema."),
            IssueIncomeInvoiceResult.Rejected rejected => Problem(
                StatusCodes.Status422UnprocessableEntity, "The PAC rejected the invoice.", rejected.Reason),
            IssueIncomeInvoiceResult.NoDigitalSeal => Problem(
                StatusCodes.Status422UnprocessableEntity, "The issuer has no CSD that is valid on the invoice's date."),
            IssueIncomeInvoiceResult.KeyReused => Problem(
                StatusCodes.Status422UnprocessableEntity, "The Idempotency-Key was already used for a different invoice."),
            IssueIncomeInvoiceResult.Duplicate => Problem(
                StatusCodes.Status409Conflict, "An identical invoice already exists with a different Idempotency-Key.",
                "To issue another one, change its folio or its date."),
            IssueIncomeInvoiceResult.InProgress => Problem(
                StatusCodes.Status409Conflict, "Another request with the same Idempotency-Key is in progress."),
            _ => Problem(
                StatusCodes.Status503ServiceUnavailable, "The invoice wasn't stamped because the PAC isn't available.",
                "Repeat the request later with the same Idempotency-Key."),
        };

    private static ProblemHttpResult Problem(int statusCode, string title, string? detail = null) =>
        TypedResults.Problem(statusCode: statusCode, title: title, detail: detail);
}

/// <param name="Id">The invoice's identifier in this service.</param>
/// <param name="Status">Stamped, or Submitted if the PAC's answer isn't known. Repeat the same request to find out.</param>
/// <param name="Total">The total that the service calculated.</param>
/// <param name="Uuid">The folio fiscal.</param>
/// <param name="StampedAt">When the PAC stamped it.</param>
/// <param name="StampedXml">The bytes of the stamped XML, in Base64. Don't change them.</param>
public sealed record IssuedInvoice(
    Guid Id, string Status, decimal Total, Guid? Uuid, DateTimeOffset? StampedAt, byte[]? StampedXml)
{
    public static IssuedInvoice From(Invoice invoice) =>
        new(invoice.Id, invoice.Status.ToString(), invoice.Total, invoice.Uuid, invoice.StampedAt, invoice.StampedXml);
}
