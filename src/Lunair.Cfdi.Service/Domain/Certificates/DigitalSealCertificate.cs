using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace Lunair.Cfdi.Service.Domain.Certificates;

/// <summary>The public part of a CSD: the certificate that a taxpayer uses to seal invoices.</summary>
public sealed class DigitalSealCertificate
{
    private const string OrganizationalUnit = "2.5.4.11";
    private const string UniqueIdentifier = "2.5.4.45";

    private readonly byte[] _content;

    private DigitalSealCertificate(X509Certificate2 certificate, string number, string rfc)
    {
        _content = certificate.RawData;
        Number = number;
        Rfc = rfc;
        ValidFrom = certificate.NotBefore.ToUniversalTime();
        ValidTo = certificate.NotAfter.ToUniversalTime();
    }

    /// <summary>The 20 digits that go in the invoice's NoCertificado.</summary>
    public string Number { get; }

    public string Rfc { get; }

    public DateTimeOffset ValidFrom { get; }

    public DateTimeOffset ValidTo { get; }

    /// <summary>The value of the invoice's Certificado.</summary>
    public string ToBase64() => Convert.ToBase64String(_content);

    /// <param name="content">The content of the .cer file.</param>
    /// <exception cref="InvalidDigitalSealException">It isn't a CSD.</exception>
    public static DigitalSealCertificate Load(ReadOnlySpan<byte> content)
    {
        using var certificate = Parse(content);

        // Only CSDs name a branch. A FIEL has the same format, but the SAT rejects invoices sealed with it.
        if (FindInSubject(certificate, OrganizationalUnit) is null)
        {
            throw new InvalidDigitalSealException("The certificate is not a CSD. It may be a FIEL.");
        }

        // Companies also have the RFC of their legal representative: "EKU9003173C9 / VADA800927DJ3".
        var rfc = FindInSubject(certificate, UniqueIdentifier)?.Split('/')[0].Trim();
        if (string.IsNullOrEmpty(rfc))
        {
            throw new InvalidDigitalSealException("The certificate has no RFC.");
        }

        return new DigitalSealCertificate(certificate, ReadNumber(certificate), rfc);
    }

    public bool Matches(RSA privateKey)
    {
        using var certificate = X509CertificateLoader.LoadCertificate(_content);
        using var publicKey = certificate.GetRSAPublicKey();

        return publicKey is not null
            && publicKey.ExportSubjectPublicKeyInfo().AsSpan().SequenceEqual(privateKey.ExportSubjectPublicKeyInfo());
    }

    private static X509Certificate2 Parse(ReadOnlySpan<byte> content)
    {
        try
        {
            return X509CertificateLoader.LoadCertificate(content);
        }
        catch (CryptographicException exception)
        {
            throw new InvalidDigitalSealException("The file is not a certificate.", exception);
        }
    }

    // The SAT stores each digit of the number as an ASCII character in the serial number.
    private static string ReadNumber(X509Certificate2 certificate)
    {
        var number = Encoding.ASCII.GetString(certificate.SerialNumberBytes.Span);

        return number.Length == 20 && number.All(char.IsAsciiDigit)
            ? number
            : throw new InvalidDigitalSealException("The certificate was not issued by the SAT.");
    }

    private static string? FindInSubject(X509Certificate2 certificate, string oid) =>
        certificate.SubjectName.EnumerateRelativeDistinguishedNames()
            .Where(name => !name.HasMultipleElements && name.GetSingleElementType().Value == oid)
            .Select(name => name.GetSingleElementValue())
            .FirstOrDefault();
}
