using Lunair.Cfdi.Service.Features.Cancellation.CancelInvoice;
using Lunair.Cfdi.Service.Shared;

namespace Lunair.Cfdi.Service.Features.Cancellation;

public static class CancellationModule
{
    public static IServiceCollection AddCancellation(this IServiceCollection services) =>
        services.AddScoped<CancelInvoiceHandler>();

    public static void MapCancellation(this IEndpointRouteBuilder app)
    {
        app.MapGroup("/invoices").RequireAuthorization(Scopes.Cancel).MapCancelInvoice();
        app.MapGroup("/invoices").RequireAuthorization(Scopes.Read).MapCheckTaxStatus();
    }
}
