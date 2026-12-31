using System.Xml.Linq;
using System.Xml.Schema;
using System.Xml.Serialization;
using Lunair.Cfdi.Service.Domain.Certificates;
using Lunair.Cfdi.Service.Infrastructure.TaxAuthority.Cfdi40;

namespace Lunair.Cfdi.Service.Infrastructure.TaxAuthority;

/// <summary>Turns an invoice into sealed XML, ready to be stamped.</summary>
public static class InvoiceSealer
{
    /// <summary>The namespace of the payment complement, whose prefix must be pago20.</summary>
    public const string PaymentsNamespace = "http://www.sat.gob.mx/Pagos20";

    private static readonly XNamespace Cfdi = "http://www.sat.gob.mx/cfd/4";
    private static readonly XNamespace Payments = PaymentsNamespace;
    private static readonly XNamespace Xsi = XmlSchema.InstanceNamespace;
    private static readonly XmlSerializer Serializer = new(typeof(Comprobante));

    /// <summary>
    /// Fills in the certificate and the seal. Don't change the returned XML: the seal would no longer be valid.
    /// </summary>
    /// <exception cref="InvalidDigitalSealException">The certificate doesn't belong to the issuer.</exception>
    public static XDocument Seal(Comprobante invoice, DigitalSealSigner signer)
    {
        if (invoice.Emisor?.Rfc != signer.Certificate.Rfc)
        {
            throw new InvalidDigitalSealException("The certificate belongs to a different RFC than the issuer's.");
        }

        invoice.NoCertificado = signer.Certificate.Number;
        invoice.Certificado = signer.Certificate.ToBase64();

        // The cadena original doesn't include the seal, so it can be added to the same document.
        var xml = Serialize(invoice);
        xml.Root!.SetAttributeValue("Sello", signer.Sign(OriginalStringGenerator.Generate(xml)));

        return xml;
    }

    private static XDocument Serialize(Comprobante invoice)
    {
        var namespaces = new XmlSerializerNamespaces();
        namespaces.Add("cfdi", Cfdi.NamespaceName);
        namespaces.Add("xsi", Xsi.NamespaceName);

        var xml = new XDocument();
        using (var writer = xml.CreateWriter())
        {
            Serializer.Serialize(writer, invoice, namespaces);
        }

        var schemaLocation = $"{Cfdi} http://www.sat.gob.mx/sitio_internet/cfd/4/cfdv40.xsd";
        if (xml.Root!.Element(Cfdi + "Complemento")?.Element(Payments + "Pagos") is { } payments)
        {
            // The SAT wants complements declared in the root.
            payments.Attributes().Where(a => a.IsNamespaceDeclaration).Remove();
            xml.Root.SetAttributeValue(XNamespace.Xmlns + "pago20", Payments.NamespaceName);
            schemaLocation += $" {Payments} http://www.sat.gob.mx/sitio_internet/cfd/Pagos/Pagos20.xsd";
        }

        xml.Root.SetAttributeValue(Xsi + "schemaLocation", schemaLocation);

        return xml;
    }
}
