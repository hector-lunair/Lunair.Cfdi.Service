using Lunair.Cfdi.Service.Domain.Certificates;
using Lunair.Cfdi.Service.Infrastructure.TaxAuthority;

namespace Lunair.Cfdi.Service.UnitTests;

/// <summary>The SAT's public test CSD. See TestCertificates/README.md.</summary>
internal static class TestCertificate
{
    public const string Password = "12345678a";

    public static byte[] Key => Read("EKU9003173C9.key");

    public static DigitalSealCertificate Load() => DigitalSealCertificate.Load(Read("EKU9003173C9.cer"));

    public static DigitalSealSigner OpenSigner() => DigitalSealSigner.Open(Load(), Key, Password);

    public static byte[] Read(string fileName) =>
        File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "TestCertificates", fileName));
}
