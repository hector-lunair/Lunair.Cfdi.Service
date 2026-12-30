namespace Lunair.Cfdi.Service.Features.DigitalSeals;

public static class DigitalSealsModule
{
    /// <summary>The scope that a token needs to upload CSDs. Separate from issuing, because it handles private keys.</summary>
    public const string UploadScope = "cfdi.digital-seals";

    public static void MapDigitalSeals(this IEndpointRouteBuilder app) =>
        app.MapGroup("/digital-seals").RequireAuthorization(UploadScope).MapUploadDigitalSeal();
}
