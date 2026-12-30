using System.Net;
using System.Xml;

namespace Lunair.Cfdi.Service.Infrastructure.TaxAuthority;

/// <summary>Reads the SAT's files from the copies in schemas/cfdi40, so nothing is downloaded.</summary>
internal sealed class EmbeddedSchemaResolver : XmlResolver
{
    private const string BaseUri = "embedded:///";

    public override ICredentials Credentials
    {
        set { }
    }

    public static XmlReader OpenReader(string fileName) =>
        XmlReader.Create(Open(fileName), settings: null, baseUri: BaseUri + fileName);

    public override Uri ResolveUri(Uri? baseUri, string? relativeUri) => new(BaseUri + relativeUri);

    public override object GetEntity(Uri absoluteUri, string? role, Type? ofObjectToReturn) =>
        Open(Path.GetFileName(absoluteUri.LocalPath));

    private static Stream Open(string fileName) =>
        typeof(EmbeddedSchemaResolver).Assembly.GetManifestResourceStream($"cfdi40/{fileName}")
            ?? throw new FileNotFoundException($"{fileName} is not one of the embedded SAT files.", fileName);
}
