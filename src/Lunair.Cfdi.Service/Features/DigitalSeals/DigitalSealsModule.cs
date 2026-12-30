using Lunair.Cfdi.Service.Shared;

namespace Lunair.Cfdi.Service.Features.DigitalSeals;

public static class DigitalSealsModule
{
    public static void MapDigitalSeals(this IEndpointRouteBuilder app) =>
        app.MapGroup("/digital-seals").RequireAuthorization(Scopes.DigitalSeals).MapUploadDigitalSeal();
}
