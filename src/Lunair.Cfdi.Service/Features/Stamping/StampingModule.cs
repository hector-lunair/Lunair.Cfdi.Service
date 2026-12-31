using Lunair.Cfdi.Service.Features.Stamping.IssuePaymentComplement;
using Lunair.Cfdi.Service.Infrastructure.Pac;
using Lunair.Cfdi.Service.Shared;

namespace Lunair.Cfdi.Service.Features.Stamping;

public static class StampingModule
{
    public static IServiceCollection AddStamping(this IServiceCollection services) =>
        services.AddScoped<InvoiceStamper>();

    public static void MapStamping(this IEndpointRouteBuilder app)
    {
        var issuing = app.MapGroup("/invoices").RequireAuthorization(Scopes.Issue);
        issuing.MapIssueIncomeInvoice();
        issuing.MapIssueExpenseInvoice();
        issuing.MapIssuePaymentComplement();

        app.MapGroup("/invoices").RequireAuthorization(Scopes.Read).MapGetInvoiceByUuid();
    }
}
