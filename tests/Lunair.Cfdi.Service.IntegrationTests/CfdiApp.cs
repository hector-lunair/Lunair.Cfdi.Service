using System.Security.Cryptography;
using Lunair.Cfdi.Service.Infrastructure.Pac;
using Lunair.Cfdi.Service.Infrastructure.Persistence;
using Lunair.Cfdi.Service.Infrastructure.TaxAuthority;
using Lunair.Cfdi.Service.IntegrationTests;
using Lunair.Cfdi.Service.UnitTests;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Testcontainers.PostgreSql;

[assembly: AssemblyFixture(typeof(CfdiApp))]

namespace Lunair.Cfdi.Service.IntegrationTests;

/// <summary>Runs the app in memory, in Development, against a temporary PostgreSQL container shared by all tests.</summary>
public sealed class CfdiApp : WebApplicationFactory<Program>, IAsyncLifetime
{
    private const string Audience = "lunair-cfdi-api";
    private const string Issuer = "https://identity.test/";

    private readonly PostgreSqlContainer _database = new PostgreSqlBuilder("postgres:18-alpine").Build();
    private readonly SymmetricSecurityKey _tokenKey = new(RandomNumberGenerator.GetBytes(32));

    /// <summary>Replaces the real PAC, so that these tests never send anything out.</summary>
    public FakePacClient Pac { get; } = new();

    /// <summary>Replaces the SAT's status service.</summary>
    public FakeTaxStatusClient TaxAuthority { get; } = new();

    public async ValueTask InitializeAsync()
    {
        await _database.StartAsync();
        _ = Server; // Starts the app once, before tests run in parallel.
        await WithServicesAsync(services => services.GetRequiredService<DigitalSealStore>().SaveAsync(
            TestCertificate.Read("EKU9003173C9.cer"), TestCertificate.Key, TestCertificate.Password, CancellationToken.None));
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await _database.DisposeAsync();
    }

    /// <summary>Runs an action with its own database context, as each request has.</summary>
    public async Task<T> WithServicesAsync<T>(Func<IServiceProvider, Task<T>> action)
    {
        await using var scope = Services.CreateAsyncScope();
        return await action(scope.ServiceProvider);
    }

    public Task<T> WithDatabaseAsync<T>(Func<CfdiDbContext, Task<T>> action) =>
        WithServicesAsync(services => action(services.GetRequiredService<CfdiDbContext>()));

    /// <summary>A client whose token has these scopes, separated by spaces.</summary>
    public HttpClient CreateClientWithScope(string scope, string audience = Audience)
    {
        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = audience,
            Claims = new Dictionary<string, object> { ["sub"] = "test", ["scope"] = scope },
            SigningCredentials = new SigningCredentials(_tokenKey, SecurityAlgorithms.HmacSha256),
        });

        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        return client;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:DefaultConnection", _database.GetConnectionString());
        builder.UseSetting("SolucionFactible:Url", "https://pac.invalid/");
        builder.UseSetting("SolucionFactible:Username", "test");
        builder.UseSetting("SolucionFactible:Password", "test");
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IPacClient>();
            services.AddSingleton<IPacClient>(Pac);
            services.RemoveAll<ITaxStatusClient>();
            services.AddSingleton<ITaxStatusClient>(TaxAuthority);

            // Checks tokens as usual, but with the tests' key instead of the one from Lunair.Identity.
            services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
            {
                options.ConfigurationManager = null;
                options.TokenValidationParameters.ValidIssuer = Issuer;
                options.TokenValidationParameters.IssuerSigningKey = _tokenKey;
            });
        });
    }
}
