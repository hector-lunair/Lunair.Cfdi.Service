using Azure.Identity;
using Lunair.Cfdi.Service.Features.Cancellation;
using Lunair.Cfdi.Service.Features.DigitalSeals;
using Lunair.Cfdi.Service.Features.Stamping;
using Lunair.Cfdi.Service.Infrastructure.Pac;
using Lunair.Cfdi.Service.Infrastructure.Persistence;
using Lunair.Cfdi.Service.Infrastructure.TaxAuthority;
using Lunair.Cfdi.Service.Shared;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<CfdiDbContext>(options =>
    options.UseNpgsql(GetRequiredSetting("ConnectionStrings:DefaultConnection")));
builder.Services.AddScoped<DigitalSealStore>();

// Encrypts the CSDs. Losing these keys, the Key Vault key or the application name makes the saved CSDs unreadable.
var dataProtection = builder.Services.AddDataProtection()
    .SetApplicationName("Lunair.Cfdi.Service")
    .PersistKeysToDbContext<CfdiDbContext>();
if (!builder.Environment.IsDevelopment())
{
    // The keys are saved next to the CSDs, so they must be encrypted with a key from outside the database.
    dataProtection.ProtectKeysWithAzureKeyVault(
        new Uri(GetRequiredSetting("DataProtection:KeyVaultKey")), new DefaultAzureCredential());
}

// Access tokens come from Lunair.Identity.
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
{
    options.Authority = GetRequiredSetting("Authentication:Authority");
    options.Audience = GetRequiredSetting("Authentication:Audience");
    options.MapInboundClaims = false;
});
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())
    .AddScopePolicies();

builder.Services.AddOptions<SolucionFactibleOptions>()
    .BindConfiguration(SolucionFactibleOptions.Section)
    .ValidateDataAnnotations()
    .ValidateOnStart();
// Don't add automatic retries: only the invoice's status tells whether it can be sent again.
builder.Services.AddHttpClient<IPacClient, SolucionFactibleClient>(client => client.Timeout = TimeSpan.FromSeconds(60));

builder.Services.AddHttpClient<ITaxStatusClient, TaxStatusClient>(client =>
{
    client.BaseAddress = new Uri(GetRequiredSetting("TaxAuthority:StatusUrl"));
    client.Timeout = TimeSpan.FromSeconds(30);
});

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddStamping();
builder.Services.AddCancellation();
builder.Services.AddValidation();
builder.Services.AddProblemDetails();
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.RespectNullableAnnotations = true;
    options.SerializerOptions.Converters.Add(new XmlTextConverter());
});
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = false);
builder.Services.AddHealthChecks();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<CfdiDbContext>().Database.MigrateAsync();
}

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseAuthentication();
app.UseAuthorization();

app.MapHealthChecks("/health").AllowAnonymous();
app.MapStamping();
app.MapCancellation();
app.MapDigitalSeals();

await app.RunAsync();

string GetRequiredSetting(string key) =>
    builder.Configuration[key] is { Length: > 0 } value
        ? value
        : throw new InvalidOperationException($"Setting '{key}' is required.");
