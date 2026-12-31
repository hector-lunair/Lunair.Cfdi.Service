# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

Lunair's service for interacting with the SAT (Mexico's tax authority). It handles the full lifecycle of a CFDI (electronic invoice): XML generation, signing (sellado), stamping (timbrado), cancellation and status checks. It is an HTTP API on .NET 11 that stores its data in PostgreSQL.

**Status:** `POST /digital-seals` saves an issuer's CSD, `POST /invoices/income`, `/expense` and `/payment` seal and stamp an invoice, `POST /invoices/{uuid}/cancellation` cancels one and `GET /invoices/{uuid}/tax-status` asks the SAT for its status. Transfers and payroll don't exist yet: for them, this file describes the design to follow. Nothing checks pending cancellations in the background, by decision: clients call `tax-status`. `README.md` documents the endpoints for clients, so update it when they change.

## Commands

```sh
docker compose up -d                                                      # local PostgreSQL, on port 5433
dotnet build Lunair.Cfdi.Service.sln
dotnet run --project src/Lunair.Cfdi.Service --launch-profile https       # https://localhost:7214/health

# Docker must be running, because the integration tests start their own PostgreSQL container
dotnet test --solution Lunair.Cfdi.Service.sln
dotnet test --project tests/Lunair.Cfdi.Service.ArchitectureTests/Lunair.Cfdi.Service.ArchitectureTests.csproj --filter-class "Lunair.Cfdi.Service.ArchitectureTests.SliceBoundaryTests"
dotnet test --project tests/Lunair.Cfdi.Service.ArchitectureTests/Lunair.Cfdi.Service.ArchitectureTests.csproj --filter-method "*Domain_does_not*"

# Migrations: the app applies them on startup, but only in Development
dotnet tool restore
dotnet ef migrations add <Name> -p src/Lunair.Cfdi.Service -o Infrastructure/Persistence/Migrations

# Stamp and cancel test invoices in the PAC's test environment with the credentials in sf.userprefs. Skipped without SF_LIVE.
SF_LIVE=1 dotnet test --project tests/Lunair.Cfdi.Service.IntegrationTests/Lunair.Cfdi.Service.IntegrationTests.csproj --filter-class "*SolucionFactibleLiveTests"

# The production image, and a check of the Azure files that changes nothing
docker build --platform linux/amd64 -f src/Lunair.Cfdi.Service/Dockerfile -t lunair-cfdi .
az bicep build -f infra/cfdi-app.bicep --stdout

schemas/generate.sh    # download the SAT's schemas and XSLT again and regenerate the CFDI classes
```

The app doesn't start without `SolucionFactible:Url` (without `?wsdl`), `:Username` and `:Password`. Locally, save them with `dotnet user-secrets`.

Tests use xUnit v3 on Microsoft.Testing.Platform (set in `global.json`), so `--filter` doesn't work and the project or solution needs its flag.

## Git and pull requests

- Start the name of every new branch with `feature/`.
- SonarQube Cloud analyzes every pull request to `main` (`.github/workflows/sonar.yml`). After you open one or push to it, run `gh pr checks <PR> --watch`. If the quality gate fails, fix the issues in the code. Don't suppress a rule or mark an issue as accepted without asking the user.
- The project's key in SonarQube is `hector-lunair_Lunair.Cfdi.Service`.

## Architecture

Vertical Slice Architecture in a single project, `src/Lunair.Cfdi.Service`:

- `Features/<Feature>/`: slices grouped by fiscal workflow (`Stamping`, `Cancellation`, `DigitalSeals`, `TaxCatalogs`). Each feature has a `<Feature>Module.cs` that registers its endpoints.
  - A complex slice (over about 200 lines) gets a folder: `CancelInvoice/` with `CancelInvoiceEndpoint`, `Command`, `Result`, `Handler` and helpers only it uses.
  - A simple one, such as a read query, is a single file directly in the feature folder: `GetInvoiceByUuid.cs`.
  - Each type of invoice is a slice with only its own rules, in a command that inherits from `InvoiceRequest`, or from `ItemizedInvoiceRequest` if it has items (`Domain/Invoices`). `InvoiceXmlMapper` builds the XML of those with items, and `IssuePaymentComplement/` has its own `PaymentXmlMapper`. `InvoiceStamper` (`Infrastructure/Pac`) seals, saves and stamps all of them.
- `Domain/`: entities, value objects and enums shared by slices (`Invoices/`, `Certificates/`).
- `Infrastructure/`: `Pac/` (PAC clients behind `IPacClient`), `TaxAuthority/` (cadena original, sealing, XSD validation; it reads the SAT's files embedded from `schemas/cfdi40`, never from the network) and `Persistence/` (EF Core `CfdiDbContext` and migrations).
- `Shared/`: code that isn't about a layer or a slice, such as endpoint filters and JSON converters.

`SliceBoundaryTests` enforces the boundaries by namespace, so namespaces must match folders:

- Features don't depend on each other, and neither do slice folders within a feature. Move what they share to `Domain`, `Infrastructure` or `Shared`.
- `Infrastructure` doesn't depend on `Features`, and `Domain` doesn't depend on any of the other three.

Use plain Minimal APIs, without Carter or MediatR. Commands validate themselves with data annotations and `IValidatableObject`, which `AddValidation()` runs before the handler.

Every endpoint needs an access token from `Lunair.Identity` for the audience `lunair-cfdi-api`, and each endpoint checks one of the scopes in `Shared/Scopes.cs`. Scopes aren't limited to a company: a token can issue for any issuer whose CSD is saved.

The first PAC is Solución Factible, a SOAP service. Its test URL and credentials are in `sf.userprefs`, which Git ignores: never print them or copy them into a tracked file.

## Azure

`infra/README.md` explains how to deploy to Azure Container Apps. Nothing deploys the Bicep files automatically, and `image.yml` does nothing until its GitHub variables exist.

- The service shares its PostgreSQL server (35 connections) and the free monthly hours of Container Apps with `Lunair.Identity`. That's why it has one replica, 5 pooled connections and no fixed schedule. Check both limits before you raise any of them.
- The app's database user can't change the schema: the administrator runs the migrations before a version that needs them is deployed.
- The repository is public, so passwords and the PAC's address are only parameters that Azure asks for. Never give them a default value.

## CFDI rules that shape the design

- **Signing is local.** The seal is an RSA-SHA256 signature, made with the issuer's CSD (its certificate for sealing invoices), over the *cadena original*, which the SAT's XSLT produces from the XML. Changing any signed data afterwards invalidates the seal.
- **Stamping goes through a PAC**, a provider authorized by the SAT, which adds the `TimbreFiscalDigital` complement with the UUID. Store the stamped XML exactly as received: never deserialize and rewrite it.
- **Don't fail over to another PAC after an ambiguous result.** The service uses several PACs, and one that timed out may still have stamped the CFDI, so sending it to another could issue the invoice twice. Fail over only when the first PAC certainly didn't stamp it. Otherwise, find out first. Record which PAC handled each CFDI.
- **Cancellation may not be immediate.** It needs a reason code (`01` to `04`; `01` also needs the UUID of the replacement CFDI), and some cancellations wait for the recipient to accept. Treat it as a process with states: the SAT's code `201` only means that it received the request, and only `202` or the status check confirm the cancellation. Repeating a request is safe.
- **To replace an invoice, issue the new one first**, with the old UUID in `relatedInvoices` under type `04`. Then cancel the old one with reason `01` and the new UUID.
- **Cancellation requests are signed here too** (`CancellationRequest`), with SHA-1 as in the PAC's example. Don't use the PAC's `cancelar`, because it needs the issuer's private key.
- **An invoice is saved as submitted before the PAC is called.** `Invoice` enforces this rule and the one above: only a pending or rejected invoice can be submitted. Call `Reject` only when the PAC certainly didn't stamp it.
- **An unanswered invoice is sent again to the same PAC, unchanged.** `IPacClient` requires that the same XML always gets the same stamp. Clients retry with the same `Idempotency-Key`. On a retry, `Refused` (such as a wrong password) doesn't prove that the first attempt failed, but `Rejected` does.
- **Two invoices can't have the same XML**, because the PAC would return the same UUID for both. A unique index on `SealedXmlHash` stops the second one before it is sent.
- **The PAC checks a payment complement's rounding.** Taxes are prorated by `amountPaid / total` with 6 decimals, and the totals in pesos are rounded only after adding everything up. If you change this, run the live tests: they cover partial payments and mixed currencies.
- **CSDs are encrypted with Data Protection.** Always go through `DigitalSealStore`, and never write a key or its password to disk or logs. Its keys are saved in the same database, so outside Development they must be encrypted with the Key Vault key in `DataProtection:KeyVaultKey`, or the service doesn't start. Losing that key, or changing the application name or purpose, makes the saved CSDs unreadable.
- **`Infrastructure/TaxAuthority/Cfdi40/Comprobante.cs` is generated.** Don't edit it: change `schemas/generate.sh`, or extend its partial classes in another file.
  - Catalog fields (`c_*`) are plain strings, because the script removes the catalog values. Neither the classes nor `schemas/cfdi40` check that a code exists.
  - Set `Fecha` with `DateTimeKind.Unspecified` and no fractions of a second. Otherwise the XML gets an offset or decimals that the schema rejects.

Take schemas, catalogs and the XSLT from the SAT's published files, and check its current documentation before relying on version-specific rules.

## Related repository

`../Lunair.Identity` is Lunair's OpenID Connect provider and the reference for conventions not covered here. Its `README.md` explains how this API should validate access tokens, under "Protect an API".
