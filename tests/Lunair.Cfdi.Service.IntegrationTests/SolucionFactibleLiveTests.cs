using System.Text.Json;
using System.Xml.Linq;
using Lunair.Cfdi.Service.Domain.Invoices;
using Lunair.Cfdi.Service.Features.Stamping;
using Lunair.Cfdi.Service.Features.Stamping.IssuePaymentComplement;
using Lunair.Cfdi.Service.Infrastructure.TaxAuthority.Cfdi40;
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
        SkipUnlessLive();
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

    [Fact]
    public async Task Cancels_a_stamped_invoice()
    {
        SkipUnlessLive();
        var token = TestContext.Current.CancellationToken;
        using var http = new HttpClient();
        var pac = new SolucionFactibleClient(http, Options.Create(ReadOptions()));
        var stamped = Assert.IsType<StampingResult.Stamped>(await pac.StampAsync(CreateSealedXml(), token));

        // The second request must not fail: repeating it is how an unanswered one is checked.
        var first = await pac.CancelAsync(CreateCancellation(stamped.Uuid), token);
        Assert.True(first is CancellationResult.Received or CancellationResult.Cancelled, first.ToString());
        var second = await pac.CancelAsync(CreateCancellation(stamped.Uuid), token);
        Assert.True(second is CancellationResult.Received or CancellationResult.Cancelled, second.ToString());
    }

    [Fact]
    public async Task Cancels_an_invoice_that_another_one_replaces()
    {
        SkipUnlessLive();
        var token = TestContext.Current.CancellationToken;
        using var http = new HttpClient();
        var pac = new SolucionFactibleClient(http, Options.Create(ReadOptions()));
        var original = Assert.IsType<StampingResult.Stamped>(await pac.StampAsync(CreateSealedXml(), token));

        var replacement = await pac.StampAsync(CreateSealedXml(replaces: original.Uuid), token);
        Assert.True(replacement is StampingResult.Stamped, replacement.ToString());
        var request = CreateCancellation(original.Uuid, "01", ((StampingResult.Stamped)replacement).Uuid);
        var result = await pac.CancelAsync(request, token);

        Assert.True(result is CancellationResult.Received or CancellationResult.Cancelled, result.ToString());
    }

    [Fact]
    public async Task Stamps_expense_invoices()
    {
        SkipUnlessLive();
        var token = TestContext.Current.CancellationToken;
        using var http = new HttpClient();
        var pac = new SolucionFactibleClient(http, Options.Create(ReadOptions()));
        var income = Assert.IsType<StampingResult.Stamped>(await pac.StampAsync(CreateSealedXml(), token));

        var creditNote = await pac.StampAsync(
            CreateSealedExpense("03", new RelatedInvoices { Type = "01", Uuids = [income.Uuid] }), token);
        Assert.True(creditNote is StampingResult.Stamped, creditNote.ToString());
        var futureDiscount = await pac.StampAsync(CreateSealedExpense("23"), token);
        Assert.True(futureDiscount is StampingResult.Stamped, futureDiscount.ToString());
    }

    [Fact]
    public async Task Stamps_payment_complements()
    {
        SkipUnlessLive();
        var token = TestContext.Current.CancellationToken;
        using var http = new HttpClient();
        var pac = new SolucionFactibleClient(http, Options.Create(ReadOptions()));
        var income = IssueIncomeInvoiceTests.CreateSample();
        income["folio"] = Guid.NewGuid().ToString();
        income["paymentMethod"] = "PPD";
        income["paymentForm"] = "99";
        var stamped = Assert.IsType<StampingResult.Stamped>(
            await pac.StampAsync(Seal(income.Deserialize<IssueIncomeInvoice.Command>(JsonSerializerOptions.Web)!), token));

        var command = CreatePayment();
        var payment = command.Payments[0];
        var invoice = payment.Invoices[0] with { Uuid = stamped.Uuid };

        // Thirds and withheld taxes, so that the amounts need rounding.
        var third = invoice with { AmountPaid = 38.67m, WithheldTaxes = [new() { Tax = "001", Rate = 0.0125m, Base = 100 }] };
        await AssertStampedAsync(payment with { Amount = 38.67m, Invoices = [third] });

        // Dollars that pay an invoice in pesos and another one in dollars.
        var pesos = invoice with { AmountPaid = 116, Equivalence = 17.8912m };
        var dollars = invoice with { AmountPaid = 33.33m, Currency = "USD" };
        await AssertStampedAsync(payment with
        {
            Currency = "USD", ExchangeRate = 17.8912m, Amount = 39.82m, Invoices = [pesos, dollars],
        });

        // Pesos that pay an invoice in dollars.
        await AssertStampedAsync(payment with
        {
            Amount = 1789.12m, Invoices = [invoice with { AmountPaid = 100, Currency = "USD", Equivalence = 0.0558933997m }],
        });

        async Task AssertStampedAsync(ReceivedPayment received)
        {
            var request = command with { Folio = Guid.NewGuid().ToString(), Payments = [received] };
            var result = await pac.StampAsync(Seal(date => PaymentXmlMapper.Map(request, date)), token);
            Assert.True(result is StampingResult.Stamped, result.ToString());
        }
    }

    private static void SkipUnlessLive() =>
        Assert.SkipUnless(Environment.GetEnvironmentVariable("SF_LIVE") == "1", "Set SF_LIVE=1 to call the PAC.");

    private static byte[] CreateCancellation(Guid uuid, string reason = "02", Guid? replacement = null)
    {
        using var signer = TestCertificate.OpenSigner();
        return CancellationRequest.Create(uuid, reason, replacement, MexicoTime.FromUtc(DateTimeOffset.UtcNow), signer);
    }

    private static byte[] CreateSealedXml(Guid? replaces = null)
    {
        var body = IssueIncomeInvoiceTests.CreateSample();
        body["folio"] = Guid.NewGuid().ToString();
        var command = body.Deserialize<IssueIncomeInvoice.Command>(JsonSerializerOptions.Web)!;
        if (replaces is { } replaced)
        {
            command = command with { RelatedInvoices = [new() { Type = "04", Uuids = [replaced] }] };
        }

        return Seal(command);
    }

    private static byte[] CreateSealedExpense(string paymentForm, params RelatedInvoices[] related)
    {
        var body = IssueIncomeInvoiceTests.CreateSample();
        body["folio"] = Guid.NewGuid().ToString();
        body["paymentForm"] = paymentForm;
        body["receiver"]!["cfdiUse"] = "G02";
        return Seal(body.Deserialize<IssueExpenseInvoice.Command>(JsonSerializerOptions.Web)! with { RelatedInvoices = related });
    }

    private static IssuePaymentComplementCommand CreatePayment()
    {
        var body = IssuePaymentComplementTests.CreateSample();
        body["folio"] = Guid.NewGuid().ToString();
        var command = body.Deserialize<IssuePaymentComplementCommand>(JsonSerializerOptions.Web)!;
        return command with { Payments = [command.Payments[0] with { Date = MexicoTime.FromUtc(DateTimeOffset.UtcNow).AddDays(-1) }] };
    }

    private static byte[] Seal(ItemizedInvoiceRequest request) => Seal(date => InvoiceXmlMapper.Map(request, date));

    private static byte[] Seal(Func<DateTime, Comprobante> map)
    {
        using var signer = TestCertificate.OpenSigner();
        var xml = InvoiceSealer.Seal(map(MexicoTime.FromUtc(DateTimeOffset.UtcNow)), signer);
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
