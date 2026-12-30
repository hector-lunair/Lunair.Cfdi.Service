using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography.Xml;
using System.Text;
using System.Xml;
using Lunair.Cfdi.Service.Infrastructure.TaxAuthority;

namespace Lunair.Cfdi.Service.UnitTests.Infrastructure.TaxAuthority;

public class CancellationRequestTests
{
    private static readonly Guid Uuid = Guid.Parse("86b8719c-2a66-4f52-8b6c-36e69c57cf5a");

    [Fact]
    public void Request_has_the_data_and_a_valid_signature()
    {
        var replacement = Guid.Parse("8c3f076a-ce2a-4847-8566-43ab1cba228c");
        var document = Load(Create("01", replacement));

        var root = document.DocumentElement!;
        var invoice = (XmlElement)root.GetElementsByTagName("Folio")[0]!;
        Assert.Equal("2026-12-30T10:00:00", root.GetAttribute("Fecha"));
        Assert.Equal("EKU9003173C9", root.GetAttribute("RfcEmisor"));
        Assert.Equal("86B8719C-2A66-4F52-8B6C-36E69C57CF5A", invoice.GetAttribute("UUID"));
        Assert.Equal("01", invoice.GetAttribute("Motivo"));
        Assert.Equal("8C3F076A-CE2A-4847-8566-43AB1CBA228C", invoice.GetAttribute("FolioSustitucion"));
        Assert.True(HasValidSignature(document));

        invoice.SetAttribute("Motivo", "02");
        Assert.False(HasValidSignature(document));
    }

    [Fact]
    public void Replacement_is_left_out_when_there_is_none() =>
        Assert.DoesNotContain("FolioSustitucion", Encoding.UTF8.GetString(Create("02", null)));

    private static byte[] Create(string reason, Guid? replacement)
    {
        using var signer = TestCertificate.OpenSigner();
        return CancellationRequest.Create(Uuid, reason, replacement, new DateTime(2026, 12, 30, 10, 0, 0), signer);
    }

    private static XmlDocument Load(byte[] xml)
    {
        var document = new XmlDocument { PreserveWhitespace = true };
        document.LoadXml(Encoding.UTF8.GetString(xml));
        return document;
    }

    private static bool HasValidSignature(XmlDocument document)
    {
        var signature = new SignedXml(document);
        signature.LoadXml((XmlElement)document.GetElementsByTagName("Signature")[0]!);
        using var certificate = X509CertificateLoader.LoadCertificate(TestCertificate.Read("EKU9003173C9.cer"));
        using var publicKey = certificate.GetRSAPublicKey();
        return signature.CheckSignature(publicKey!);
    }
}
