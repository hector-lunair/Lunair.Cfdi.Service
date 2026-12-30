using System.Security.Cryptography;
using Lunair.Cfdi.Service.Domain.Certificates;
using Lunair.Cfdi.Service.Infrastructure.TaxAuthority;

namespace Lunair.Cfdi.Service.UnitTests.Infrastructure.TaxAuthority;

public class DigitalSealSignerTests
{
    [Fact]
    public void Rejects_a_wrong_password() => AssertRejected(TestCertificate.Key, "wrong", "password");

    [Fact]
    public void Rejects_a_file_that_is_not_a_key() => AssertRejected([1, 2, 3], TestCertificate.Password, "not valid");

    [Fact]
    public void Rejects_the_key_of_another_certificate()
    {
        using var other = RSA.Create(2048);
        var key = other.ExportEncryptedPkcs8PrivateKey(
            "other", new PbeParameters(PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, 2048));

        AssertRejected(key, "other", "another certificate");
    }

    private static void AssertRejected(byte[] key, string password, string message)
    {
        var exception = Assert.Throws<InvalidDigitalSealException>(
            () => DigitalSealSigner.Open(TestCertificate.Load(), key, password));

        Assert.Contains(message, exception.Message);
    }
}
