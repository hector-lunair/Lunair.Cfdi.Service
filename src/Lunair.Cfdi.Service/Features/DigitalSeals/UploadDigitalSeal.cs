using System.ComponentModel.DataAnnotations;
using Lunair.Cfdi.Service.Domain.Certificates;
using Lunair.Cfdi.Service.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Lunair.Cfdi.Service.Features.DigitalSeals;

/// <summary>
/// Saves the CSD of an issuer, or replaces its key and password if it was already saved.
/// The files come in Base64 because form uploads can be written to disk, and the key must not be.
/// </summary>
public static class UploadDigitalSeal
{
    // The SAT's files have less than 3 KB.
    private const int MaxFileLength = 10_000;

    public static void MapUploadDigitalSeal(this IEndpointRouteBuilder app) => app.MapPost("/", HandleAsync);

    private static async Task<Results<Ok<Response>, ProblemHttpResult>> HandleAsync(
        Request request, DigitalSealStore seals, CancellationToken cancellationToken)
    {
        try
        {
            var certificate = await seals.SaveAsync(
                request.Certificate, request.PrivateKey, request.Password, cancellationToken);

            return TypedResults.Ok(
                new Response(certificate.Number, certificate.Rfc, certificate.ValidFrom, certificate.ValidTo));
        }
        catch (InvalidDigitalSealException exception)
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status422UnprocessableEntity, title: "The CSD is not valid.", detail: exception.Message);
        }
    }

    // Not a record, because its ToString would show the password.
    public sealed class Request
    {
        /// <summary>The content of the .cer file, in Base64.</summary>
        [Length(1, MaxFileLength)]
        public required byte[] Certificate { get; init; }

        /// <summary>The content of the .key file, in Base64.</summary>
        [Length(1, MaxFileLength)]
        public required byte[] PrivateKey { get; init; }

        /// <summary>The password of the .key file.</summary>
        [Required]
        public required string Password { get; init; }
    }

    /// <param name="Number">The certificate's 20 digits.</param>
    /// <param name="Rfc">The issuer that the CSD belongs to.</param>
    /// <param name="ValidFrom">When it starts being valid.</param>
    /// <param name="ValidTo">When it expires.</param>
    public sealed record Response(string Number, string Rfc, DateTimeOffset ValidFrom, DateTimeOffset ValidTo);
}
