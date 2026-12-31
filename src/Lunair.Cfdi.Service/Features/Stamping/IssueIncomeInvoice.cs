using System.ComponentModel.DataAnnotations;
using Lunair.Cfdi.Service.Domain.Invoices;
using Lunair.Cfdi.Service.Infrastructure.Pac;
using Lunair.Cfdi.Service.Infrastructure.TaxAuthority;
using Lunair.Cfdi.Service.Shared;
using Microsoft.AspNetCore.Mvc;

namespace Lunair.Cfdi.Service.Features.Stamping;

/// <summary>Issues an income invoice (type I), for a sale or a service.</summary>
public static class IssueIncomeInvoice
{
    public static void MapIssueIncomeInvoice(this IEndpointRouteBuilder app) => app.MapPost("/income", HandleAsync);

    private static async Task<IResult> HandleAsync(
        Command command,
        [FromHeader(Name = "Idempotency-Key"), Required, StringLength(Invoice.MaxIdempotencyKeyLength)] string idempotencyKey,
        InvoiceStamper stamper,
        CancellationToken cancellationToken) =>
        (await stamper.IssueAsync(command, date => InvoiceXmlMapper.Map(command, date), idempotencyKey, cancellationToken))
            .ToResponse();

    public sealed record Command : ItemizedInvoiceRequest
    {
        public override InvoiceType Type => InvoiceType.Income;

        // Credit notes and returns are expense invoices, and 05 is only for transfers.
        protected override IReadOnlyList<string> RelationTypes => ["02", "04", "06", "07"];
    }
}
