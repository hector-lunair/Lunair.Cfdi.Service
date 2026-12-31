using System.Xml.Linq;
using System.Xml.Schema;

namespace Lunair.Cfdi.Service.Infrastructure.TaxAuthority;

/// <summary>Validates an invoice against the SAT's schema, except for the catalog codes.</summary>
public static class XsdSchemaValidator
{
    // Once compiled, the schemas can be shared between threads.
    private static readonly Lazy<XmlSchemaSet> Schemas = new(Load);

    /// <returns>The problems found, or an empty list if the invoice is valid.</returns>
    public static IReadOnlyList<string> Validate(XDocument invoice)
    {
        var problems = new List<string>();
        invoice.Validate(Schemas.Value, (_, problem) => problems.Add(problem.Message));

        return problems;
    }

    private static XmlSchemaSet Load()
    {
        var schemas = new XmlSchemaSet { XmlResolver = new EmbeddedSchemaResolver() };
        foreach (var fileName in new[] { "cfdv40.xsd", "Pagos20.xsd" })
        {
            using var reader = EmbeddedSchemaResolver.OpenReader(fileName);
            schemas.Add(targetNamespace: null, reader);
        }

        schemas.Compile();

        return schemas;
    }
}
