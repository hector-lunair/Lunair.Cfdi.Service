# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

Lunair's service for interacting with the SAT (Mexico's tax authority). It handles the full lifecycle of a CFDI (electronic invoice): XML generation, signing (sellado), stamping (timbrado), cancellation and status checks. It is an HTTP API on .NET 11 that stores its data in PostgreSQL.

**Status:** only the empty solution, `/health` and the architecture tests exist. The rest of this file describes the design to follow.

## Commands

```sh
dotnet build Lunair.Cfdi.Service.sln
dotnet run --project src/Lunair.Cfdi.Service --launch-profile https       # https://localhost:7214/health

dotnet test --solution Lunair.Cfdi.Service.sln
dotnet test --project tests/Lunair.Cfdi.Service.ArchitectureTests/Lunair.Cfdi.Service.ArchitectureTests.csproj --filter-class "Lunair.Cfdi.Service.ArchitectureTests.SliceBoundaryTests"
dotnet test --project tests/Lunair.Cfdi.Service.ArchitectureTests/Lunair.Cfdi.Service.ArchitectureTests.csproj --filter-method "*Domain_does_not*"
```

Tests use xUnit v3 on Microsoft.Testing.Platform (set in `global.json`), so `--filter` doesn't work and the project or solution needs its flag.

## Architecture

Vertical Slice Architecture in a single project, `src/Lunair.Cfdi.Service`:

- `Features/<Feature>/`: slices grouped by fiscal workflow (`Stamping`, `Cancellation`, `TaxCatalogs`). Each feature has a `<Feature>Module.cs` that registers its endpoints.
  - A complex slice (over about 200 lines) gets a folder: `IssueIncomeInvoice/` with `IssueIncomeInvoiceEndpoint`, `Command`, `Validator`, `Handler` and helpers only it uses, such as `InvoiceXmlMapper`.
  - A simple one, such as a read query, is a single file directly in the feature folder: `GetInvoiceByUuid.cs`.
- `Domain/`: entities, value objects and enums shared by slices (`Invoices/`, `Certificates/`).
- `Infrastructure/`: `Pac/` (PAC clients behind `IPacClient`), `TaxAuthority/` (cadena original, sealing, XSD validation) and `Persistence/` (EF Core `CfdiDbContext` and migrations).
- `Shared/`: pipeline behaviors (validation, idempotency, logging) and exceptions.

`SliceBoundaryTests` enforces the boundaries by namespace, so namespaces must match folders:

- Features don't depend on each other, and neither do slice folders within a feature. Move what they share to `Domain`, `Infrastructure` or `Shared`.
- `Infrastructure` doesn't depend on `Features`, and `Domain` doesn't depend on any of the other three.

Not decided yet, so ask the user: Carter or plain Minimal APIs, the library for the pipeline behaviors, and which PACs to support.

## CFDI rules that shape the design

- **Signing is local.** The seal is an RSA-SHA256 signature, made with the issuer's CSD (its certificate for sealing invoices), over the *cadena original*, which the SAT's XSLT produces from the XML. Changing any signed data afterwards invalidates the seal.
- **Stamping goes through a PAC**, a provider authorized by the SAT, which adds the `TimbreFiscalDigital` complement with the UUID. Store the stamped XML exactly as received: never deserialize and rewrite it.
- **Don't fail over to another PAC after an ambiguous result.** The service uses several PACs, and one that timed out may still have stamped the CFDI, so sending it to another could issue the invoice twice. Fail over only when the first PAC certainly didn't stamp it. Otherwise, find out first. Record which PAC handled each CFDI.
- **Cancellation may not be immediate.** It needs a reason code (`01` to `04`; `01` also needs the UUID of the replacement CFDI), and some cancellations wait for the recipient to accept. Treat it as a process with states, and confirm the result with a status check.
- **CFDIs and CSDs are stored in PostgreSQL.** Encrypt the CSD private key and its password before saving them, with a key kept outside the database.

Take schemas, catalogs and the XSLT from the SAT's published files, and check its current documentation before relying on version-specific rules.

## Related repository

`../Lunair.Identity` is Lunair's OpenID Connect provider and the reference for conventions not covered here. Its `README.md` explains how this API should validate access tokens, under "Protect an API".
