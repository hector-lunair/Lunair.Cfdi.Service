using Azure.Identity;
using Lunair.Cfdi.Service.Infrastructure.Persistence;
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

builder.Services.AddHealthChecks();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<CfdiDbContext>().Database.MigrateAsync();
}

app.MapHealthChecks("/health");

await app.RunAsync();

string GetRequiredSetting(string key) =>
    builder.Configuration[key] is { Length: > 0 } value
        ? value
        : throw new InvalidOperationException($"Setting '{key}' is required.");
