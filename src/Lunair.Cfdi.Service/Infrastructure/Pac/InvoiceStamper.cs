using System.Security.Cryptography;
using System.Text.Json;
using System.Xml.Linq;
using Lunair.Cfdi.Service.Domain.Invoices;
using Lunair.Cfdi.Service.Infrastructure.Persistence;
using Lunair.Cfdi.Service.Infrastructure.TaxAuthority;
using Lunair.Cfdi.Service.Infrastructure.TaxAuthority.Cfdi40;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Lunair.Cfdi.Service.Infrastructure.Pac;

/// <summary>Seals, saves and stamps invoices of any type.</summary>
public partial class InvoiceStamper(
    CfdiDbContext database,
    DigitalSealStore seals,
    IEnumerable<IPacClient> pacs,
    TimeProvider clock,
    ILogger<InvoiceStamper> logger)
{
    /// <summary>Issues the invoice or, if the key was already used, continues with the same one.</summary>
    /// <param name="request">The data of the invoice.</param>
    /// <param name="map">Creates the content of a new invoice, given its date.</param>
    /// <param name="idempotencyKey">Chosen by the client.</param>
    /// <param name="cancellationToken">Only stops it before the invoice is sent to the PAC.</param>
    public async Task<IssueInvoiceResult> IssueAsync(
        InvoiceRequest request, Func<DateTime, Comprobante> map, string idempotencyKey, CancellationToken cancellationToken)
    {
        var requestHash = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(request, request.GetType()));
        var invoice = await database.Invoices.SingleOrDefaultAsync(
            i => i.IssuerRfc == request.Issuer.Rfc && i.IdempotencyKey == idempotencyKey, cancellationToken);

        if (invoice is null)
        {
            var (created, failure) = await CreateAsync(request, map, idempotencyKey, requestHash, cancellationToken);
            if (created is null)
            {
                return failure!;
            }

            invoice = created;
            database.Invoices.Add(invoice);
        }
        else if (invoice.Type != request.Type || !invoice.RequestHash.AsSpan().SequenceEqual(requestHash))
        {
            return new IssueInvoiceResult.KeyReused();
        }

        return invoice.Status == StampingStatus.Stamped
            ? new IssueInvoiceResult.Issued(invoice)
            : await StampAsync(invoice, cancellationToken);
    }

    private async Task<(Invoice? Invoice, IssueInvoiceResult? Failure)> CreateAsync(
        InvoiceRequest request, Func<DateTime, Comprobante> map, string idempotencyKey, byte[] requestHash,
        CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var date = request.Date ?? MexicoTime.FromUtc(now);

        using var signer = await seals.OpenSignerAsync(request.Issuer.Rfc, MexicoTime.ToUtc(date), cancellationToken);
        if (signer is null)
        {
            return (null, new IssueInvoiceResult.NoDigitalSeal());
        }

        var content = map(date);
        var xml = InvoiceSealer.Seal(content, signer);
        if (XsdSchemaValidator.Validate(xml) is { Count: > 0 } problems)
        {
            return (null, new IssueInvoiceResult.Invalid(problems));
        }

        return (new Invoice
        {
            Type = request.Type,
            IssuerRfc = request.Issuer.Rfc,
            ReceiverRfc = request.Receiver.Rfc,
            Series = request.Series,
            Folio = request.Folio,
            Total = content.Total,
            Currency = content.Moneda,
            CreatedAt = now,
            SealedXml = ToBytes(xml),
            IdempotencyKey = idempotencyKey,
            RequestHash = requestHash,
        }, null);
    }

    private async Task<IssueInvoiceResult> StampAsync(Invoice invoice, CancellationToken cancellationToken)
    {
        // An unanswered invoice can only go to the same PAC, which returns the same stamp if it already stamped it.
        var isRetry = invoice.Status == StampingStatus.Submitted;
        var pac = isRetry ? pacs.Single(p => p.Name == invoice.Pac) : pacs.First();
        if (!isRetry)
        {
            invoice.Submit(pac.Name);
            try
            {
                await database.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException exception) when (IsConflict(exception))
            {
                return await DescribeConflictAsync(invoice, cancellationToken);
            }
        }

        // From here on, the answer must be saved even if the client disconnects.
        var result = await pac.StampAsync(invoice.SealedXml, CancellationToken.None);
        switch (result)
        {
            case StampingResult.Stamped stamped:
                invoice.Stamp(stamped.Uuid, stamped.StampedXml, stamped.StampedAt);
                break;
            case StampingResult.Rejected rejected:
                invoice.Reject(rejected.Reason);
                break;
            case StampingResult.Refused refused when !isRetry:
                invoice.Reject(refused.Reason);
                break;
        }

        LogResult(invoice.Id, pac.Name, result.GetType().Name, invoice.Status);

        try
        {
            await database.SaveChangesAsync(CancellationToken.None);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Another request with the same key saved its answer first.
            await database.Entry(invoice).ReloadAsync(CancellationToken.None);
            return invoice.Status == StampingStatus.Stamped
                ? new IssueInvoiceResult.Issued(invoice)
                : new IssueInvoiceResult.InProgress();
        }

        return result switch
        {
            StampingResult.Stamped => new IssueInvoiceResult.Issued(invoice),
            StampingResult.Rejected rejected => new IssueInvoiceResult.Rejected(rejected.Reason),
            StampingResult.Refused when !isRetry => new IssueInvoiceResult.PacUnavailable(),
            _ => new IssueInvoiceResult.Unconfirmed(invoice),
        };
    }

    // An invoice that was not saved conflicts with another one because of its key or its XML.
    private async Task<IssueInvoiceResult> DescribeConflictAsync(Invoice invoice, CancellationToken cancellationToken) =>
        await database.Invoices.AnyAsync(
            i => i.IssuerRfc == invoice.IssuerRfc && i.IdempotencyKey == invoice.IdempotencyKey, cancellationToken)
            ? new IssueInvoiceResult.InProgress()
            : new IssueInvoiceResult.Duplicate();

    private static bool IsConflict(DbUpdateException exception) =>
        exception is DbUpdateConcurrencyException
        || exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };

    private static byte[] ToBytes(XDocument xml)
    {
        using var stream = new MemoryStream();
        xml.Save(stream, SaveOptions.DisableFormatting);
        return stream.ToArray();
    }

    // The PAC's message isn't logged, because it can include the taxpayer's data.
    [LoggerMessage(LogLevel.Information, "PAC {Pac} answered {Result} for invoice {InvoiceId}, which is now {Status}")]
    private partial void LogResult(Guid invoiceId, string pac, string result, StampingStatus status);
}
