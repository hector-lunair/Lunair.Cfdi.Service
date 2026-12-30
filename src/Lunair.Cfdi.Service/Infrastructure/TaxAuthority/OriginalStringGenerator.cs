using System.Xml.Linq;
using System.Xml.Xsl;

namespace Lunair.Cfdi.Service.Infrastructure.TaxAuthority;

/// <summary>Generates the cadena original, the text that is signed to seal an invoice.</summary>
public static class OriginalStringGenerator
{
    // Compiling the SAT's stylesheets is slow. Once loaded, the transform can be shared between threads.
    private static readonly Lazy<XslCompiledTransform> Transform = new(Load);

    public static string Generate(XDocument invoice)
    {
        using var reader = invoice.CreateReader();
        using var writer = new StringWriter();
        Transform.Value.Transform(reader, arguments: null, writer);

        return writer.ToString();
    }

    private static XslCompiledTransform Load()
    {
        using var reader = EmbeddedSchemaResolver.OpenReader("cadenaoriginal_4_0.xslt");
        var transform = new XslCompiledTransform();
        transform.Load(reader, XsltSettings.Default, new EmbeddedSchemaResolver());

        return transform;
    }
}
