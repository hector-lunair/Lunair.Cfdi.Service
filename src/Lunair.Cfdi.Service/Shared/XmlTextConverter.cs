using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml;

namespace Lunair.Cfdi.Service.Shared;

/// <summary>Rejects text with characters that XML can't contain, such as most control characters.</summary>
public sealed class XmlTextConverter : JsonConverter<string>
{
    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        try
        {
            return reader.GetString() is { } text ? XmlConvert.VerifyXmlChars(text) : null;
        }
        catch (XmlException exception)
        {
            throw new JsonException("The text has characters that XML can't contain.", exception);
        }
    }

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value);
}
