using Lunair.Cfdi.Service.Features.Stamping.IssueIncomeInvoice;
using Lunair.Cfdi.Service.Shared;

namespace Lunair.Cfdi.Service.Features.Stamping;

public static class StampingModule
{
    public static IServiceCollection AddStamping(this IServiceCollection services) =>
        services.AddScoped<IssueIncomeInvoiceHandler>();

    public static void MapStamping(this IEndpointRouteBuilder app)
    {
        app.MapGroup("/invoices").RequireAuthorization(Scopes.Issue).MapIssueIncomeInvoice();
        app.MapGroup("/invoices").RequireAuthorization(Scopes.Read).MapGetInvoiceByUuid();
    }
}
