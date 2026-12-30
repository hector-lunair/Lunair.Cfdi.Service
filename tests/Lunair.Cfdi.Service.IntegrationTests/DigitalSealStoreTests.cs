using Lunair.Cfdi.Service.Domain.Certificates;
using Lunair.Cfdi.Service.Infrastructure.Persistence;
using Lunair.Cfdi.Service.UnitTests;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Lunair.Cfdi.Service.IntegrationTests;

public class DigitalSealStoreTests(CfdiApp app)
{
    private const string Rfc = "EKU9003173C9";
    private static readonly DateTimeOffset WhileValid = new(2026, 12, 29, 10, 30, 0, TimeSpan.FromHours(-6));

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Saved_csd_can_sign_and_its_secrets_are_encrypted()
    {
        await SaveAsync(TestCertificate.Password);
        await SaveAsync(TestCertificate.Password); // Saving it again replaces it.

        using var signer = await OpenSignerAsync(Rfc, WhileValid);
        using var original = TestCertificate.OpenSigner();
        Assert.Equal(original.Sign("||4.0||"), signer!.Sign("||4.0||"));

        var saved = await app.WithDatabaseAsync(database =>
            database.DigitalSeals.SingleAsync(s => s.Number == signer.Certificate.Number, Token));
        Assert.Equal(-1, saved.ProtectedKey.AsSpan().IndexOf(TestCertificate.Key.AsSpan(0, 32)));
        Assert.Equal(-1, saved.ProtectedPassword.AsSpan().IndexOf("12345678a"u8));
    }

    [Fact]
    public async Task There_is_no_signer_without_a_valid_csd()
    {
        await SaveAsync(TestCertificate.Password);

        Assert.Null(await OpenSignerAsync(Rfc, WhileValid.AddYears(1)));
        Assert.Null(await OpenSignerAsync("AAA010101AAA", WhileValid));
    }

    [Fact]
    public Task Csd_with_a_wrong_password_is_not_saved() =>
        Assert.ThrowsAsync<InvalidDigitalSealException>(() => SaveAsync("wrong"));

    private Task<DigitalSealCertificate> SaveAsync(string password) => app.WithServicesAsync(services =>
        services.GetRequiredService<DigitalSealStore>()
            .SaveAsync(TestCertificate.Read("EKU9003173C9.cer"), TestCertificate.Key, password, Token));

    private Task<Lunair.Cfdi.Service.Infrastructure.TaxAuthority.DigitalSealSigner?> OpenSignerAsync(string rfc, DateTimeOffset time) =>
        app.WithServicesAsync(services => services.GetRequiredService<DigitalSealStore>().OpenSignerAsync(rfc, time, Token));
}
