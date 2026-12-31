using System.ComponentModel.DataAnnotations;
using Lunair.Cfdi.Service.Domain.Invoices;
using Lunair.Cfdi.Service.Infrastructure.Pac;
using Lunair.Cfdi.Service.Shared;
using Microsoft.AspNetCore.Mvc;

namespace Lunair.Cfdi.Service.Features.Stamping.IssuePaymentComplement;

/// <summary>Issues a payment complement (type P), for the payments of invoices with the payment method PPD.</summary>
public static class IssuePaymentComplementEndpoint
{
    public static void MapIssuePaymentComplement(this IEndpointRouteBuilder app) => app.MapPost("/payment", HandleAsync);

    private static async Task<IResult> HandleAsync(
        IssuePaymentComplementCommand command,
        [FromHeader(Name = "Idempotency-Key"), Required, StringLength(Invoice.MaxIdempotencyKeyLength)] string idempotencyKey,
        InvoiceStamper stamper,
        CancellationToken cancellationToken) =>
        (await stamper.IssueAsync(command, date => PaymentXmlMapper.Map(command, date), idempotencyKey, cancellationToken))
            .ToResponse();
}
