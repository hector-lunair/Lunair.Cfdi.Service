using Lunair.Cfdi.Service.Domain.Invoices;
using Lunair.Cfdi.Service.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Lunair.Cfdi.Service.Features.Stamping;

/// <summary>Returns a stamped invoice as it was saved, without asking the PAC or the SAT.</summary>
public static class GetInvoiceByUuid
{
    public static void MapGetInvoiceByUuid(this IEndpointRouteBuilder app) => app.MapGet("/{uuid:guid}", HandleAsync);

    private static async Task<Results<Ok<Response>, NotFound>> HandleAsync(
        Guid uuid, CfdiDbContext database, CancellationToken cancellationToken) =>
        await database.Invoices.AsNoTracking().SingleOrDefaultAsync(i => i.Uuid == uuid, cancellationToken) is { } invoice
            ? TypedResults.Ok(new Response(
                invoice.Id, uuid, invoice.Type.ToString(), invoice.IssuerRfc, invoice.ReceiverRfc, invoice.Series, invoice.Folio,
                invoice.Total, invoice.Currency, invoice.StampedAt, invoice.StampedXml, invoice.Cancellation?.Status.ToString()))
            : TypedResults.NotFound();

    /// <param name="CancellationStatus">Requested, Cancelled or Rejected. Null if nobody asked to cancel it.</param>
    public sealed record Response(
        Guid Id, Guid Uuid, string Type, string IssuerRfc, string ReceiverRfc, string? Series, string? Folio,
        decimal Total, string Currency, DateTimeOffset? StampedAt, byte[]? StampedXml, string? CancellationStatus);
}
