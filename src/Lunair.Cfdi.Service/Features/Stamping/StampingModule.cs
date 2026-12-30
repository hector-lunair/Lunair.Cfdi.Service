using Lunair.Cfdi.Service.Features.Stamping.IssueIncomeInvoice;

namespace Lunair.Cfdi.Service.Features.Stamping;

public static class StampingModule
{
    /// <summary>The scope that a token needs to issue invoices.</summary>
    public const string IssueScope = "cfdi.issue";

    public static IServiceCollection AddStamping(this IServiceCollection services) =>
        services.AddScoped<IssueIncomeInvoiceHandler>();

    public static void MapStamping(this IEndpointRouteBuilder app) =>
        app.MapGroup("/invoices").RequireAuthorization(IssueScope).MapIssueIncomeInvoice();
}
