using System.Text.Json;
using System.Xml.Linq;
using Lunair.Cfdi.Service.Features.Stamping.IssueIncomeInvoice;
using Lunair.Cfdi.Service.Infrastructure.Pac;
using Lunair.Cfdi.Service.Infrastructure.TaxAuthority;
using Lunair.Cfdi.Service.UnitTests;
using Microsoft.Extensions.Options;

namespace Lunair.Cfdi.Service.IntegrationTests;

/// <summary>
/// Sends an invoice of the SAT's test company to the PAC's test environment, with the credentials in sf.userprefs.
/// It only runs when SF_LIVE is 1.
/// </summary>
public class SolucionFactibleLiveTests
{
    [Fact]
    public async Task Sending_the_same_invoice_twice_returns_the_same_stamp()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("SF_LIVE") == "1", "Set SF_LIVE=1 to call the PAC.");
        var token = TestContext.Current.CancellationToken;
        using var http = new HttpClient();
        var pac = new SolucionFactibleClient(http, Options.Create(ReadOptions()));
        var sealedXml = CreateSealedXml();

        var first = await pac.StampAsync(sealedXml, token);
        Assert.True(first is StampingResult.Stamped, first.ToString());
        var second = await pac.StampAsync(sealedXml, token);
        Assert.True(second is StampingResult.Stamped, second.ToString());

        Assert.Equal(((StampingResult.Stamped)first).Uuid, ((StampingResult.Stamped)second).Uuid);
    }

    private static byte[] CreateSealedXml()
    {
        var command = IssueIncomeInvoiceTests.CreateSample()
            .Deserialize<IssueIncomeInvoiceCommand>(JsonSerializerOptions.Web)!;
        using var signer = TestCertificate.OpenSigner();
        var xml = InvoiceSealer.Seal(InvoiceXmlMapper.Map(command, MexicoTime.FromUtc(DateTimeOffset.UtcNow)), signer);
        using var stream = new MemoryStream();
        xml.Save(stream, SaveOptions.DisableFormatting);
        return stream.ToArray();
    }

    private static SolucionFactibleOptions ReadOptions()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder.FullName, "sf.userprefs")))
        {
            folder = folder.Parent ?? throw new FileNotFoundException("sf.userprefs isn't in the repository's folder.");
        }

        var values = File.ReadAllLines(Path.Combine(folder.FullName, "sf.userprefs"))
            .Select(line => line.Split([':', '='], 2, StringSplitOptions.TrimEntries))
            .Where(parts => parts.Length == 2)
            .ToDictionary(parts => parts[0], parts => parts[1], StringComparer.OrdinalIgnoreCase);

        return new()
        {
            Url = values["url"].Split('?')[0],
            Username = values["Usuario"],
            Password = values["Contraseña"],
        };
    }
}
