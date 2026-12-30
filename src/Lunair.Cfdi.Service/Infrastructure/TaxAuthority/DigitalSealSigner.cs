using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography.Xml;
using System.Text;
using System.Xml;
using Lunair.Cfdi.Service.Domain.Certificates;

namespace Lunair.Cfdi.Service.Infrastructure.TaxAuthority;

/// <summary>Signs with the private key of a CSD. Dispose it to clear the key from memory.</summary>
public sealed class DigitalSealSigner : IDisposable
{
    private readonly RSA _privateKey;

    private DigitalSealSigner(DigitalSealCertificate certificate, RSA privateKey)
    {
        Certificate = certificate;
        _privateKey = privateKey;
    }

    public DigitalSealCertificate Certificate { get; }

    /// <param name="certificate">The certificate that the key belongs to.</param>
    /// <param name="encryptedKey">The content of the .key file.</param>
    /// <param name="password">The password of the .key file.</param>
    /// <exception cref="InvalidDigitalSealException">The key can't be opened or belongs to another certificate.</exception>
    public static DigitalSealSigner Open(DigitalSealCertificate certificate, ReadOnlySpan<byte> encryptedKey, string password)
    {
        var privateKey = RSA.Create();
        try
        {
            privateKey.ImportEncryptedPkcs8PrivateKey(password, encryptedKey, out _);
            if (!certificate.Matches(privateKey))
            {
                throw new InvalidDigitalSealException("The private key belongs to another certificate.");
            }

            return new DigitalSealSigner(certificate, privateKey);
        }
        catch (CryptographicException exception)
        {
            privateKey.Dispose();
            throw new InvalidDigitalSealException("The private key is not valid or its password is wrong.", exception);
        }
        catch
        {
            privateKey.Dispose();
            throw;
        }
    }

    public string Sign(string originalString) => Convert.ToBase64String(
        _privateKey.SignData(Encoding.UTF8.GetBytes(originalString), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));

    /// <summary>
    /// Creates the signature of a cancellation request. It uses SHA-1, as in the PAC's example for CFDI 4.0, unlike the seal of invoices.
    /// </summary>
    /// <returns>The signature, to be added at the end of the root element.</returns>
    public XmlElement SignXml(XmlDocument document)
    {
        var reference = new Reference("") { DigestMethod = SignedXml.XmlDsigSHA1Url };
        reference.AddTransform(new XmlDsigEnvelopedSignatureTransform());

        using var certificate = X509CertificateLoader.LoadCertificate(Convert.FromBase64String(Certificate.ToBase64()));
        var keyInfo = new KeyInfo();
        keyInfo.AddClause(new KeyInfoX509Data(certificate));

        var signature = new SignedXml(document) { SigningKey = _privateKey, KeyInfo = keyInfo };
        signature.SignedInfo!.CanonicalizationMethod = SignedXml.XmlDsigCanonicalizationUrl;
        signature.SignedInfo.SignatureMethod = SignedXml.XmlDsigRSASHA1Url;
        signature.AddReference(reference);
        signature.ComputeSignature();

        return signature.GetXml();
    }

    public void Dispose() => _privateKey.Dispose();
}
