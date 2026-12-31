# Azure infrastructure

| File | Creates |
|---|---|
| `create-database.sql` | The `lunair_cfdi` database and its user, on the server of `Lunair.Identity` |
| `cfdi.bicep` | Managed identities, the Key Vault with its secrets and encryption key, and GitHub's permission to push images |
| `cfdi-app.bicep` | The container app, its domain and GitHub's permission to update it |

Both Bicep files go to the resource group `rg-lunair-cfdi-prd`. The Container Apps environment, the `crlunairprd` registry and the `lunair-identity` PostgreSQL server already exist and aren't managed here: see `infra` in `Lunair.Identity`.

## Limits of the free services

- **The app only runs while it's used.** A request starts it, so the first one is slow, and it stops about 5 minutes after the last one. Azure gives 180,000 free vCPU-seconds a month to the whole subscription, about 200 hours at this size, and the office hours of `Lunair.Identity` already take almost all of them. Hours beyond that are charged.
- **The database server allows 35 connections in total.** This service can use up to 10, and only while a new version replaces the old one. `Lunair.Identity` can use up to 32, so lower its `Maximum Pool Size` from 8 to 6 in its `identity.bicep`: 24 and 10 fit.
- The Key Vault isn't free, but it charges a small amount per operation.

## First deployment

Run everything from the repository root, signed in with `az login` and `gh auth login`.

1. Create the database and its tables. This lets your computer through the firewall for as long as it takes, and needs Docker. `psql` asks for the password of the administrator `lunair`, and the first command also asks for a new password for `lunair_cfdi`, which step 2 needs:

   ```sh
   dotnet tool restore
   dotnet ef migrations script --idempotent -p src/Lunair.Cfdi.Service -o migrate.sql
   server=lunair-identity.postgres.database.azure.com
   ip=$(curl -s https://api.ipify.org)
   az postgres flexible-server firewall-rule create -g rg-lunair-identity-prd \
     --server-name lunair-identity --name cfdi-migration --start-ip-address $ip --end-ip-address $ip

   docker run --rm -it -v "$PWD/infra/create-database.sql:/create.sql:ro" postgres:18-alpine \
     psql -f /create.sql "host=$server dbname=postgres user=lunair sslmode=require"
   docker run --rm -it -v "$PWD/migrate.sql:/migrate.sql:ro" postgres:18-alpine \
     psql -v ON_ERROR_STOP=1 -q -f /migrate.sql "host=$server dbname=lunair_cfdi user=lunair sslmode=require"

   rm migrate.sql
   az postgres flexible-server firewall-rule delete -g rg-lunair-identity-prd \
     --server-name lunair-identity --name cfdi-migration --yes
   ```

2. Create the identities and the Key Vault. It asks for the password of `lunair_cfdi` and for the PAC's address (without `?wsdl`), user and password. Use the PAC's test account until you want to issue real invoices:

   ```sh
   az group create -n rg-lunair-cfdi-prd -l mexicocentral
   az deployment group create -g rg-lunair-cfdi-prd -f infra/cfdi.bicep --query properties.outputs
   ```

3. Let GitHub sign in, with the values that the previous step printed, and push the first image. Azure can take a few minutes to accept the sign-in:

   ```sh
   gh variable set AZURE_CLIENT_ID --body <githubClientId>
   gh variable set AZURE_TENANT_ID --body <tenantId>
   gh variable set AZURE_SUBSCRIPTION_ID --body <subscriptionId>
   gh workflow run image.yml --ref main
   ```

   When it finishes, its summary shows the tag of the image.

4. Create the app without its domain:

   ```sh
   az deployment group create -g rg-lunair-cfdi-prd -f infra/cfdi-app.bicep \
     -p imageTag=<tag> useDomain=false --query properties.outputs
   ```

5. In GoDaddy, open **DNS** for `lunair.mx` and add these two records, using the values that the previous step printed:

   | Type | Name | Value |
   |---|---|---|
   | CNAME | `cfdi` | `defaultAddress` |
   | TXT | `asuid.cfdi` | `domainVerificationCode` |

6. Once `dig +short cfdi.lunair.mx` shows the address, connect the domain. The HTTPS certificate can take several minutes:

   ```sh
   az deployment group create -g rg-lunair-cfdi-prd -f infra/cfdi-app.bicep \
     -p imageTag=<tag> useDomain=true
   curl https://cfdi.lunair.mx/health
   ```

   Keep both DNS records: Azure needs them to renew the certificate.

7. Turn on the deployment of new versions:

   ```sh
   gh variable set DEPLOY_ENABLED --body true
   ```

8. In the Admin area of `Lunair.Identity`, add the scopes in the main [`README.md`](../README.md#endpoints) and allow them in the apps that need them. Then save a test CSD with `POST /digital-seals`. `/health` doesn't check the database or the Key Vault, but this request needs both.

## New versions

After each merge that changes the app, the `Build and deploy` workflow tests it, pushes its image and runs `deploy-app.sh`. The current version keeps working until the new one is ready, and stays if the new one doesn't start.

To go back to an earlier version, run the script yourself with one of the registry's tags. The next merge deploys the newest version again.

```sh
az acr repository show-tags -n crlunairprd --repository lunair-cfdi --orderby time_desc
infra/deploy-app.sh <tag>
```

### Database changes

A version with new migrations isn't deployed until you say the database is ready, so the workflow stops with an error:

1. Apply the migrations as in step 1 of the first deployment, without `create-database.sql`. The current version keeps running meanwhile, so new migrations must not remove or rename anything it uses.
2. In GitHub, open **Actions → Build and deploy → Run workflow** and select the option that says the database already has the changes.

## Start issuing real invoices

1. Empty the database, because the test invoices and CSDs would be mixed with the real ones. **This deletes everything in it**, so only do it before the first real invoice. Open the firewall as in step 1, connect to `lunair_cfdi` as `lunair` and run:

   ```sql
   TRUNCATE "Invoices", "DigitalSeals";
   ```

2. Run step 2 again with the PAC's production address and account. It asks for all the values again. Azure can take up to 30 minutes to give them to the app.
3. Save the real CSDs with `POST /digital-seals`.

## Infrastructure changes

Nothing deploys the Bicep files automatically. To see what a deployment would change, replace `create` with `what-if`.

When you deploy `cfdi-app.bicep` again, use `useDomain=true` and the tag that is running, or you'd disconnect the domain or change the version:

```sh
az containerapp show -g rg-lunair-cfdi-prd -n ca-lunair-cfdi-prd \
  --query 'properties.template.containers[0].image' -o tsv
```

**Don't delete the `data-protection` key or its old versions.** The saved CSDs can't be read without them.
