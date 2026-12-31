# Lunair.Cfdi.Service

HTTP API that issues and cancels CFDIs, Mexico's electronic invoices, with the SAT (the tax authority). It builds the XML, seals it with the issuer's certificate (CSD), has it stamped by an authorized provider (PAC) and stores the result in PostgreSQL.

| Path | Contents |
|---|---|
| `src/Lunair.Cfdi.Service` | The API |
| `tests` | Unit, integration and architecture tests |
| `schemas` | The SAT's schemas and XSLT, and the script that generates the CFDI classes from them |
| `infra` | The Azure resources and [how to deploy them](infra/README.md) |
| `compose.yaml` | PostgreSQL for local development |

The design and the rules behind it are in [`CLAUDE.md`](CLAUDE.md).

## Run locally

You need the [.NET 11 SDK](https://dotnet.microsoft.com/download), Docker, an account in the test environment of Solución Factible (the PAC), and `Lunair.Identity` running at `https://localhost:7204` to get access tokens.

1. Save the PAC's test account outside the repository. The app doesn't start without it:

   ```sh
   dotnet user-secrets set "SolucionFactible:Url" "<service URL, without ?wsdl>" -p src/Lunair.Cfdi.Service
   dotnet user-secrets set "SolucionFactible:Username" "<user>" -p src/Lunair.Cfdi.Service
   dotnet user-secrets set "SolucionFactible:Password" "<password>" -p src/Lunair.Cfdi.Service
   ```

2. Start the database and the app:

   ```sh
   dotnet dev-certs https --trust   # first time only
   docker compose up -d
   dotnet run --project src/Lunair.Cfdi.Service --launch-profile https
   ```

3. Open <https://localhost:7214/health>. It shows `Healthy`.

In Development, the app applies migrations on startup. To stop the database, run `docker compose down`. Adding `-v` also **deletes its data**.

## Endpoints

Every endpoint except `/health` needs an access token from `Lunair.Identity` for the audience `lunair-cfdi-api`, with the scope in the table. Register the scopes in its Admin area first. A token isn't limited to one company: it can issue for any issuer whose CSD is saved.

| Endpoint | Scope | What it does |
|---|---|---|
| `POST /digital-seals` | `cfdi.digital-seals` | Saves an issuer's CSD, encrypted |
| `POST /invoices/income` | `cfdi.issue` | Issues an income invoice, for a sale or a service |
| `POST /invoices/expense` | `cfdi.issue` | Issues an expense invoice, such as a credit note |
| `POST /invoices/payment` | `cfdi.issue` | Issues a payment complement, for the payments of invoices with `PPD` |
| `GET /invoices/{uuid}` | `cfdi.read` | Returns a stamped invoice with its XML |
| `POST /invoices/{uuid}/cancellation` | `cfdi.cancel` | Requests the cancellation of an invoice |
| `GET /invoices/{uuid}/tax-status` | `cfdi.read` | Asks the SAT for the status of an invoice and saves the result of its cancellation |

Transfers and payroll aren't supported yet.

### Save a CSD

Send the `.cer` and `.key` files in Base64, with the password of the key:

```json
{ "certificate": "<Base64>", "privateKey": "<Base64>", "password": "<password>" }
```

### Issue an invoice

Send an `Idempotency-Key` header with a value of your own for each invoice, of up to 100 characters. The service calculates the amounts and totals. Codes are the SAT's.

```sh
curl https://localhost:7214/invoices/income \
  -H "Authorization: Bearer $TOKEN" -H "Idempotency-Key: order-1001" -H "Content-Type: application/json" \
  -d '{
    "series": "F",
    "folio": "1001",
    "placeOfIssue": "42501",
    "paymentForm": "03",
    "paymentMethod": "PUE",
    "issuer": { "rfc": "EKU9003173C9", "name": "ESCUELA KEMPER URGATE", "taxRegime": "601" },
    "receiver": {
      "rfc": "URE180429TM6", "name": "UNIVERSIDAD ROBOTICA ESPAÑOLA",
      "postalCode": "86991", "taxRegime": "601", "cfdiUse": "G03"
    },
    "items": [{
      "productCode": "01010101", "quantity": 1, "unitCode": "H87", "description": "Producto de prueba",
      "unitPrice": 100, "taxObject": "02", "transferredTaxes": [{ "tax": "002", "rate": 0.16 }]
    }]
  }'
```

| Response | Meaning |
|---|---|
| `201` | Stamped. The body has the UUID and the stamped XML in Base64. Keep those bytes unchanged. |
| `202` | The PAC didn't give a clear answer, so the invoice may be stamped. Repeat the same request to find out. |
| `400` | The data is invalid. Nothing was sent to the PAC. |
| `409` | The same key is being processed, or an identical invoice has another key. |
| `422` | The PAC rejected it, the issuer has no valid CSD, or the key was used for a different invoice. |
| `503` | It wasn't stamped, because the PAC isn't available. Repeat it later. |

**Always repeat a request with the same key and the same body.** A new key can issue the invoice twice.

### Issue an expense invoice

It has the same fields and responses as an income invoice, with these differences:

- `paymentMethod` must be `PUE`.
- `relatedInvoices` is required, with the invoices that it refunds or discounts. The exception is a discount on future sales, which uses `23` as its `paymentForm`.

```json
"relatedInvoices": [{ "type": "01", "uuids": ["<UUID of the income invoice>"] }]
```

| Type | Relation | Income | Expense |
|---|---|---|---|
| `01` | Credit note | | ✓ |
| `02` | Debit note | ✓ | |
| `03` | Returned goods | | ✓ |
| `04` | Replaces the related invoices | ✓ | ✓ |
| `06` | Invoices earlier transfers of goods | ✓ | ✓ |
| `07` | Applies an advance payment | ✓ | ✓ |

The service doesn't check that the related invoices exist, because they may have been issued elsewhere.

### Issue a payment complement

An invoice with the payment method `PPD` needs one for each payment received, by the fifth day of the following month. It uses the same responses and `Idempotency-Key` as the other invoices. Send the common fields (`series`, `folio`, `date`, `placeOfIssue`, `issuer` and `receiver`), with `CP01` as the receiver's `cfdiUse`, and the payments:

```json
"payments": [{
  "date": "2026-12-29T12:00:00",
  "paymentForm": "03",
  "amount": 58,
  "operationNumber": "SPEI-1",
  "invoices": [{
    "uuid": "<UUID of the income invoice>",
    "installment": 1,
    "total": 116,
    "previousBalance": 116,
    "amountPaid": 58,
    "taxObject": "02",
    "transferredTaxes": [{ "tax": "002", "rate": 0.16, "base": 100 }]
  }]
}]
```

- **Taxes:** copy `total` and the base of each tax from the whole invoice. The service calculates the part that this payment covers.
- **Balance:** the service doesn't keep track of what is owed. Send the number of the payment in `installment` and what was owed before it in `previousBalance`.
- **Currencies:** a payment that isn't in pesos needs `currency` and `exchangeRate`. An invoice in a different currency than its payment also needs `equivalence`: how many units of the invoice's currency equal one of the payment's.
- **Corrections:** to replace a payment complement, send its UUID in `relatedInvoices` under type `04`. It's the only type accepted.

### Cancel an invoice

```json
{ "reason": "02" }
```

| Reason | When |
|---|---|
| `01` | It has errors and another invoice replaces it. Also send `replacementUuid`. |
| `02` | It has errors and nothing replaces it |
| `03` | The operation didn't happen |
| `04` | The operation is included in a global invoice |

To replace an invoice, first issue the new one with the old UUID in `relatedInvoices`, under type `04`. Then cancel the old one with reason `01`.

The response is `200` if the invoice is cancelled, or `202` if the request was only received: the recipient may have to accept it. **The service doesn't check pending cancellations by itself.** Call `GET /invoices/{uuid}/tax-status` until its `cancellationStatus` is `Cancelled` or `Rejected`.

## Run the tests

Docker must be running: the tests start a temporary PostgreSQL container, so they never touch your local database. They don't call the PAC or the SAT.

```sh
dotnet test --solution Lunair.Cfdi.Service.sln
```

The live tests stamp and cancel invoices in the PAC's test environment. They read the account from `sf.userprefs`, a file in the root of the repository that Git ignores, with the lines `url`, `Usuario` and `Contraseña` written as `name: value`:

```sh
SF_LIVE=1 dotnet test --project tests/Lunair.Cfdi.Service.IntegrationTests/Lunair.Cfdi.Service.IntegrationTests.csproj --filter-class "*SolucionFactibleLiveTests"
```

GitHub Actions runs the tests, except the live ones, with a SonarQube Cloud analysis on pull requests and pushes to `main`.

## Database migrations

```sh
dotnet tool restore
dotnet ef migrations add <Name> -p src/Lunair.Cfdi.Service -o Infrastructure/Persistence/Migrations
```

Restart the app to apply the migration locally.

## Production

The service runs in Azure Container Apps once you follow [`infra/README.md`](infra/README.md). The app doesn't migrate the production database itself: generate a script and run it before deploying a release that changes the schema.

```sh
dotnet ef migrations script --idempotent -p src/Lunair.Cfdi.Service -o migrate.sql
```

Required settings, as environment variables:

| Setting | Value |
|---|---|
| `ConnectionStrings__DefaultConnection` | PostgreSQL connection string |
| `Authentication__Authority` | Public URL of `Lunair.Identity` |
| `Authentication__Audience` | `lunair-cfdi-api` |
| `DataProtection__KeyVaultKey` | URL of the Azure Key Vault key that protects the saved CSDs |
| `SolucionFactible__Url`, `__Username`, `__Password` | The PAC's production service, without `?wsdl`, and its account |

- **Don't lose the Key Vault key or the `DataProtectionKeys` table.** Without them, the saved CSDs can't be read and have to be uploaded again.
- The app signs in to Key Vault with `DefaultAzureCredential`, such as a managed identity that can wrap and unwrap with the key.
- To sign in with a user-assigned identity, as in Azure Container Apps, set `AZURE_CLIENT_ID` to its client ID.
- Keep the connection string and the PAC's password in Key Vault, never in this repository.
