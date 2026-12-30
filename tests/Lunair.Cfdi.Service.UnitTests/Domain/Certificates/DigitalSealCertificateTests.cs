using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Lunair.Cfdi.Service.Domain.Certificates;

namespace Lunair.Cfdi.Service.UnitTests.Domain.Certificates;

public class DigitalSealCertificateTests
{
    [Fact]
    public void Reads_the_data_of_a_csd()
    {
        var certificate = TestCertificate.Load();

        Assert.Equal("30001000000500003416", certificate.Number);
        Assert.Equal("EKU9003173C9", certificate.Rfc);
        Assert.Equal(new DateTimeOffset(2023, 5, 18, 11, 43, 51, TimeSpan.Zero), certificate.ValidFrom);
        Assert.Equal(new DateTimeOffset(2027, 5, 18, 11, 43, 51, TimeSpan.Zero), certificate.ValidTo);
        Assert.Equal(TestCertificate.Read("EKU9003173C9.cer"), Convert.FromBase64String(certificate.ToBase64()));
    }

    [Fact]
    public void Rejects_a_fiel() => AssertRejected(TestCertificate.Read("EKU9003173C9-fiel.cer"), "FIEL");

    [Fact]
    public void Rejects_a_file_that_is_not_a_certificate() => AssertRejected([1, 2, 3], "not a certificate");

    [Theory]
    [InlineData("CN=Test, OU=Branch", "no RFC")]
    [InlineData("CN=Test, OU=Branch, OID.2.5.4.45=EKU9003173C9", "not issued by the SAT")]
    public void Rejects_a_certificate_from_another_authority(string subject, string message)
    {
        using var key = RSA.Create(2048);
        using var certificate = new CertificateRequest(subject, key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)
            .CreateSelfSigned(DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(1));

        AssertRejected(certificate.RawData, message);
    }

    private static void AssertRejected(byte[] content, string message)
    {
        var exception = Assert.Throws<InvalidDigitalSealException>(() => DigitalSealCertificate.Load(content));

        Assert.Contains(message, exception.Message);
    }
}
