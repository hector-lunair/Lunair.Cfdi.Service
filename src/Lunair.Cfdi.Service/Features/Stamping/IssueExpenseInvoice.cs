using System.ComponentModel.DataAnnotations;
using Lunair.Cfdi.Service.Domain.Invoices;
using Lunair.Cfdi.Service.Infrastructure.Pac;
using Lunair.Cfdi.Service.Infrastructure.TaxAuthority;
using Lunair.Cfdi.Service.Shared;
using Microsoft.AspNetCore.Mvc;

namespace Lunair.Cfdi.Service.Features.Stamping;

/// <summary>Issues an expense invoice (type E), for a refund, a return, a discount or an applied advance payment.</summary>
public static class IssueExpenseInvoice
{
    public static void MapIssueExpenseInvoice(this IEndpointRouteBuilder app) => app.MapPost("/expense", HandleAsync);

    private static async Task<IResult> HandleAsync(
        Command command,
        [FromHeader(Name = "Idempotency-Key"), Required, StringLength(Invoice.MaxIdempotencyKeyLength)] string idempotencyKey,
        InvoiceStamper stamper,
        CancellationToken cancellationToken) =>
        (await stamper.IssueAsync(command, date => InvoiceXmlMapper.Map(command, date), idempotencyKey, cancellationToken))
            .ToResponse();

    public sealed record Command : ItemizedInvoiceRequest
    {
        // Novación. The SAT's guide uses it for discounts on future sales, which have no invoice to refer to yet.
        private const string FutureDiscount = "23";

        public override InvoiceType Type => InvoiceType.Expense;

        // Debit notes are income invoices, and 05 is only for transfers.
        protected override IReadOnlyList<string> RelationTypes => ["01", "03", "04", "06", "07"];

        public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            foreach (var problem in base.Validate(validationContext))
            {
                yield return problem;
            }

            if (PaymentMethod != "PUE")
            {
                yield return new("The payment method of an expense invoice must be PUE.", [nameof(PaymentMethod)]);
            }

            if (RelatedInvoices.Count == 0 && PaymentForm != FutureDiscount)
            {
                yield return new(
                    $"An expense invoice needs related invoices, unless its payment form is {FutureDiscount}.",
                    [nameof(RelatedInvoices)]);
            }
        }
    }
}
