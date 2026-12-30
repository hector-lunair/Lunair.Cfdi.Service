using Lunair.Cfdi.Service.Domain.Invoices;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Lunair.Cfdi.Service.Infrastructure.Persistence;

public class CfdiDbContext(DbContextOptions<CfdiDbContext> options) : DbContext(options), IDataProtectionKeyContext
{
    public DbSet<Invoice> Invoices => Set<Invoice>();

    public DbSet<StoredDigitalSeal> DigitalSeals => Set<StoredDigitalSeal>();

    /// <summary>The keys that encrypt the CSDs. Without them, the CSDs can't be read.</summary>
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Invoice>(invoice =>
        {
            invoice.Property(i => i.Type).HasConversion<string>();
            invoice.Property(i => i.Status).HasConversion<string>();
            invoice.Property(i => i.IssuerRfc).HasMaxLength(13);
            invoice.Property(i => i.ReceiverRfc).HasMaxLength(13);
            invoice.Property(i => i.Series).HasMaxLength(25);
            invoice.Property(i => i.Folio).HasMaxLength(40);
            invoice.Property(i => i.Currency).HasMaxLength(3);
            invoice.Property(i => i.IdempotencyKey).HasMaxLength(Invoice.MaxIdempotencyKeyLength);
            invoice.HasIndex(i => i.Uuid).IsUnique();
            invoice.HasIndex(i => new { i.IssuerRfc, i.IdempotencyKey }).IsUnique();
            invoice.HasIndex(i => i.SealedXmlHash).IsUnique();
            invoice.HasIndex(i => new { i.IssuerRfc, i.CreatedAt });

            invoice.Ignore(i => i.IsCancellationPending);
            invoice.OwnsOne(i => i.Cancellation, cancellation =>
            {
                cancellation.Property(c => c.Status).HasConversion<string>().IsRequired();
                cancellation.Property(c => c.Reason).HasMaxLength(2);
            });

            // Two requests can't submit the same invoice at once: the second one fails to save.
            invoice.Property<uint>("Version").IsRowVersion();
        });

        modelBuilder.Entity<StoredDigitalSeal>(seal =>
        {
            seal.HasKey(s => s.Number);
            seal.Property(s => s.Number).HasMaxLength(20);
            seal.Property(s => s.Rfc).HasMaxLength(13);
            seal.HasIndex(s => s.Rfc);
        });
    }
}
