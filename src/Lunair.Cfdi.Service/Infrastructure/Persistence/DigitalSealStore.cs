using System.Security.Cryptography;
using System.Text;
using Lunair.Cfdi.Service.Domain.Certificates;
using Lunair.Cfdi.Service.Infrastructure.TaxAuthority;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace Lunair.Cfdi.Service.Infrastructure.Persistence;

/// <summary>Saves CSDs with the private key and its password encrypted.</summary>
public class DigitalSealStore(CfdiDbContext database, IDataProtectionProvider dataProtection)
{
    // Changing it makes the saved CSDs unreadable.
    private const string Purpose = "DigitalSeals";

    /// <summary>Saves a CSD, or replaces its key and password if it was already saved.</summary>
    /// <param name="certificateFile">The content of the .cer file.</param>
    /// <param name="keyFile">The content of the .key file.</param>
    /// <param name="password">The password of the .key file.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <exception cref="InvalidDigitalSealException">The files or the password aren't valid.</exception>
    public async Task<DigitalSealCertificate> SaveAsync(
        byte[] certificateFile, byte[] keyFile, string password, CancellationToken cancellationToken)
    {
        var certificate = DigitalSealCertificate.Load(certificateFile);
        using (DigitalSealSigner.Open(certificate, keyFile, password))
        {
            // Only checks that the key can be used.
        }

        var protector = CreateProtector(certificate.Number);
        var protectedKey = protector.Protect(keyFile);
        var protectedPassword = protector.Protect(Encoding.UTF8.GetBytes(password));

        var seal = await database.DigitalSeals.FindAsync([certificate.Number], cancellationToken);
        if (seal is null)
        {
            database.DigitalSeals.Add(new StoredDigitalSeal
            {
                Number = certificate.Number,
                Rfc = certificate.Rfc,
                ValidFrom = certificate.ValidFrom,
                ValidTo = certificate.ValidTo,
                Certificate = certificateFile,
                ProtectedKey = protectedKey,
                ProtectedPassword = protectedPassword,
            });
        }
        else
        {
            seal.ProtectedKey = protectedKey;
            seal.ProtectedPassword = protectedPassword;
        }

        await database.SaveChangesAsync(cancellationToken);
        return certificate;
    }

    /// <returns>A signer with the newest CSD of the issuer that is valid at that time, or null if there is none.</returns>
    public async Task<DigitalSealSigner?> OpenSignerAsync(string rfc, DateTimeOffset time, CancellationToken cancellationToken)
    {
        var utcTime = time.ToUniversalTime();
        var seal = await database.DigitalSeals.AsNoTracking()
            .Where(s => s.Rfc == rfc && s.ValidFrom <= utcTime && s.ValidTo >= utcTime)
            .OrderByDescending(s => s.ValidFrom)
            .FirstOrDefaultAsync(cancellationToken);
        if (seal is null)
        {
            return null;
        }

        var protector = CreateProtector(seal.Number);
        var key = protector.Unprotect(seal.ProtectedKey);
        var password = protector.Unprotect(seal.ProtectedPassword);
        try
        {
            return DigitalSealSigner.Open(
                DigitalSealCertificate.Load(seal.Certificate), key, Encoding.UTF8.GetString(password));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            CryptographicOperations.ZeroMemory(password);
        }
    }

    // The number is part of the purpose, so a key can't be moved to another certificate's row.
    private IDataProtector CreateProtector(string number) => dataProtection.CreateProtector(Purpose, number);
}
