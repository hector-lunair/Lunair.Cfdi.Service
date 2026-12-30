using System.Security.Cryptography;
using System.Text.Json;
using System.Xml.Linq;
using Lunair.Cfdi.Service.Domain.Invoices;
using Lunair.Cfdi.Service.Infrastructure.Pac;
using Lunair.Cfdi.Service.Infrastructure.Persistence;
using Lunair.Cfdi.Service.Infrastructure.TaxAuthority;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Lunair.Cfdi.Service.Features.Stamping.IssueIncomeInvoice;

public partial class IssueIncomeInvoiceHandler(
    CfdiDbContext database,
    DigitalSealStore seals,
    IEnumerable<IPacClient> pacs,
    TimeProvider clock,
    ILogger<IssueIncomeInvoiceHandler> logger)
{
    /// <summary>Issues the invoice or, if the key was already used, continues with the same one.</summary>
    public async Task<IssueIncomeInvoiceResult> HandleAsync(
        IssueIncomeInvoiceCommand command, string idempotencyKey, CancellationToken cancellationToken)
    {
        var requestHash = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(command));
        var invoice = await database.Invoices.SingleOrDefaultAsync(
            i => i.IssuerRfc == command.Issuer.Rfc && i.IdempotencyKey == idempotencyKey, cancellationToken);

        if (invoice is null)
        {
            var (created, failure) = await CreateAsync(command, idempotencyKey, requestHash, cancellationToken);
            if (created is null)
            {
                return failure!;
            }

            invoice = created;
            database.Invoices.Add(invoice);
        }
        else if (!invoice.RequestHash.AsSpan().SequenceEqual(requestHash))
        {
            return new IssueIncomeInvoiceResult.KeyReused();
        }

        return invoice.Status == StampingStatus.Stamped
            ? new IssueIncomeInvoiceResult.Issued(invoice)
            : await StampAsync(invoice, cancellationToken);
    }

    private async Task<(Invoice? Invoice, IssueIncomeInvoiceResult? Failure)> CreateAsync(
        IssueIncomeInvoiceCommand command, string idempotencyKey, byte[] requestHash, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var date = command.Date ?? MexicoTime.FromUtc(now);

        using var signer = await seals.OpenSignerAsync(command.Issuer.Rfc, MexicoTime.ToUtc(date), cancellationToken);
        if (signer is null)
        {
            return (null, new IssueIncomeInvoiceResult.NoDigitalSeal());
        }

        var content = InvoiceXmlMapper.Map(command, date);
        var xml = InvoiceSealer.Seal(content, signer);
        if (XsdSchemaValidator.Validate(xml) is { Count: > 0 } problems)
        {
            return (null, new IssueIncomeInvoiceResult.Invalid(problems));
        }

        return (new Invoice
        {
            Type = InvoiceType.Income,
            IssuerRfc = command.Issuer.Rfc,
            ReceiverRfc = command.Receiver.Rfc,
            Series = command.Series,
            Folio = command.Folio,
            Total = content.Total,
            Currency = command.Currency,
            CreatedAt = now,
            SealedXml = ToBytes(xml),
            IdempotencyKey = idempotencyKey,
            RequestHash = requestHash,
        }, null);
    }

    private async Task<IssueIncomeInvoiceResult> StampAsync(Invoice invoice, CancellationToken cancellationToken)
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
                ? new IssueIncomeInvoiceResult.Issued(invoice)
                : new IssueIncomeInvoiceResult.InProgress();
        }

        return result switch
        {
            StampingResult.Stamped => new IssueIncomeInvoiceResult.Issued(invoice),
            StampingResult.Rejected rejected => new IssueIncomeInvoiceResult.Rejected(rejected.Reason),
            StampingResult.Refused when !isRetry => new IssueIncomeInvoiceResult.PacUnavailable(),
            _ => new IssueIncomeInvoiceResult.Unconfirmed(invoice),
        };
    }

    // An invoice that was not saved conflicts with another one because of its key or its XML.
    private async Task<IssueIncomeInvoiceResult> DescribeConflictAsync(Invoice invoice, CancellationToken cancellationToken) =>
        await database.Invoices.AnyAsync(
            i => i.IssuerRfc == invoice.IssuerRfc && i.IdempotencyKey == invoice.IdempotencyKey, cancellationToken)
            ? new IssueIncomeInvoiceResult.InProgress()
            : new IssueIncomeInvoiceResult.Duplicate();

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
