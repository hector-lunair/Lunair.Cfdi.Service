using Lunair.Cfdi.Service.Domain.Invoices;
using Microsoft.EntityFrameworkCore;

namespace Lunair.Cfdi.Service.IntegrationTests;

public class InvoiceStorageTests(CfdiApp app)
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Stamped_xml_is_saved_exactly_as_received()
    {
        // A byte order mark and Windows line endings, which a text conversion could change.
        byte[] stampedXml = [0xEF, 0xBB, 0xBF, .. "<cfdi:Comprobante\r\n Nombre=\"Diseño\" />"u8];
        var uuid = Guid.NewGuid();
        var id = await SaveNewAsync();

        await app.WithDatabaseAsync(async database =>
        {
            var invoice = await database.Invoices.SingleAsync(i => i.Id == id, Token);
            invoice.Submit("test");
            invoice.Stamp(uuid, stampedXml, DateTimeOffset.UtcNow);
            return await database.SaveChangesAsync(Token);
        });

        var saved = await app.WithDatabaseAsync(database => database.Invoices.SingleAsync(i => i.Uuid == uuid, Token));
        Assert.Equal(id, saved.Id);
        Assert.Equal(StampingStatus.Stamped, saved.Status);
        Assert.Equal(stampedXml, saved.StampedXml);
        Assert.Equal("116.00", saved.Total.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task Invoice_cannot_be_submitted_twice_at_the_same_time()
    {
        var id = await SaveNewAsync();

        await app.WithDatabaseAsync(async first =>
        {
            var invoice = await first.Invoices.SingleAsync(i => i.Id == id, Token);
            await app.WithDatabaseAsync(async second =>
            {
                (await second.Invoices.SingleAsync(i => i.Id == id, Token)).Submit("second");
                return await second.SaveChangesAsync(Token);
            });

            invoice.Submit("first");
            return await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => first.SaveChangesAsync(Token));
        });
    }

    private Task<Guid> SaveNewAsync() => app.WithDatabaseAsync(async database =>
    {
        var invoice = new Invoice
        {
            Type = InvoiceType.Income,
            IssuerRfc = "EKU9003173C9",
            ReceiverRfc = "XAXX010101000",
            Total = 116.00m,
            Currency = "MXN",
            CreatedAt = DateTimeOffset.UtcNow,
            SealedXml = Guid.NewGuid().ToByteArray(),
            IdempotencyKey = Guid.NewGuid().ToString(),
            RequestHash = [1],
        };
        database.Invoices.Add(invoice);
        await database.SaveChangesAsync(Token);
        return invoice.Id;
    });
}
