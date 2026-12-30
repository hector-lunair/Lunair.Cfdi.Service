using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Lunair.Cfdi.Service.Domain.Certificates;
using Lunair.Cfdi.Service.Infrastructure.TaxAuthority;

namespace Lunair.Cfdi.Service.UnitTests.Infrastructure.TaxAuthority;

public class InvoiceSealerTests
{
    // Generated with xsltproc and the SAT's stylesheet, to check .NET's result against another XSLT processor.
    private const string ExpectedOriginalString =
        "||4.0|2026-12-29T10:30:00|03|30001000000500003416|100.00|MXN|116.00|I|01|PUE|42501"
        + "|EKU9003173C9|ESCUELA KEMPER URGATE|601|XAXX010101000|PUBLICO EN GENERAL|42501|616|S01"
        + "|01010101|1|H87|Diseño de logotipo & más|100.00|100.00|02|100.00|002|Tasa|0.160000|16.00|100.00|002|Tasa|0.160000|16.00|16.00||";

    [Fact]
    public void Sealed_invoice_is_valid_and_its_seal_matches_the_original_string()
    {
        using var signer = TestCertificate.OpenSigner();
        var invoice = TestInvoices.Create();
        invoice.Conceptos[0].Descripcion = "Diseño  de logotipo & más";

        var xml = InvoiceSealer.Seal(invoice, signer);

        Assert.Empty(XsdSchemaValidator.Validate(xml));
        Assert.Equal(ExpectedOriginalString, OriginalStringGenerator.Generate(xml));

        using var certificate = X509CertificateLoader.LoadCertificate(
            Convert.FromBase64String(xml.Root!.Attribute("Certificado")!.Value));
        using var publicKey = certificate.GetRSAPublicKey();
        Assert.True(publicKey!.VerifyData(
            Encoding.UTF8.GetBytes(ExpectedOriginalString),
            Convert.FromBase64String(xml.Root.Attribute("Sello")!.Value),
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1));
    }

    [Fact]
    public void Rejects_the_certificate_of_another_issuer()
    {
        using var signer = TestCertificate.OpenSigner();
        var invoice = TestInvoices.Create();
        invoice.Emisor.Rfc = "AAA010101AAA";

        Assert.Throws<InvalidDigitalSealException>(() => InvoiceSealer.Seal(invoice, signer));
    }

    [Fact]
    public void Validation_reports_a_date_with_a_time_zone()
    {
        using var signer = TestCertificate.OpenSigner();
        var invoice = TestInvoices.Create();
        invoice.Fecha = DateTime.SpecifyKind(invoice.Fecha, DateTimeKind.Utc);

        Assert.Contains(XsdSchemaValidator.Validate(InvoiceSealer.Seal(invoice, signer)), problem => problem.Contains("Fecha"));
    }
}
