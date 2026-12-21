
## Ä‘ĹşĹˇâ‚¬ Infrastructure Provisioning

[![Provision Azure Infrastructure](https://github.com/MichRacz00/spring-memo/actions/workflows/create-azure-resources.yml/badge.svg)](https://github.com/MichRacz00/spring-memo/actions/workflows/create-azure-resources.yml)

### Deployed environments

<!-- environments:start (updated automatically by create-azure-resources.yml) -->
| Environment | URL |
|---|---|
| Production | _pending first deployment_ |
| Development | _pending first deployment_ |
<!-- environments:end -->

This project uses a robust **GitHub Actions** workflow (`create-azure-resources.yml`) to manage the entire Azure infrastructure lifecycle. It is designed to be **idempotent** and **self-healing**, handling complex dependencies like Identity, Key Vaults, and Role Assignments automatically. Deploys a complete project environment from the ground up. The Entra ID app registration used for sign-in lives in a separate personal tenant and is created/updated by the pipeline (see [Entra app registration](#entra-app-registration-personal-tenant)).

### Workflow Architecture

The pipeline is split into three logical jobs to ensure dependencies are resolved before deployment attempts begin.

#### 1. Prerequisites Job
This job prepares the Azure environment state to prevent common deployment failures:
*   **Docker Image Resolution:** Calculates the correct `ghcr.io` image tag based on the repository.
*   **Key Vault Self-Healing:** Checks for "Soft-Deleted" Key Vaults (which block deployment) and automatically **purges** them to allow fresh creation.

#### 2. Deploy Infrastructure Job
This job selects the app registration mode (automatic via the `ENTRA_*` variables, else the manual `APP_CLIENT_ID` / `APP_CLIENT_SECRET` fallback), then executes **Bicep** templates at the Subscription scope:
*   **Resource Group:** Creates the target resource group.
*   **Base Infra:** Deploys Key Vault and App Configuration.
*   **Database:** Deploys Cosmos DB and saves the Master Key directly to Key Vault.
*   **Storage:** Deploys Blob Storage.
*   **Application:** Deploys the ASP.NET Core (.NET 10) Container App with **System-Assigned Managed Identity**.
*   **RBAC:** Assigns granular permissions (Data Reader, Secrets User) to the Managed Identity.
*   **App registration:** Created/updated in the personal tenant, then its client ID/secret are written to App Configuration / Key Vault (see below). The job summary lists the redirect URIs.

### Key Features

*   **Idempotency:** Safe to run multiple times. It updates existing resources or creates missing ones without duplication.
*   **Secret handling:** The Entra client secret is created in the personal tenant at run time (or taken from the manual environment secret), saved in **Azure Key Vault** (App Configuration holds only a Key Vault reference), and masked in logs.
*   **Secure by Default:** The application uses **Managed Identity** for all backend connections (Config, Storage, Key Vault). No connection strings are passed to the container environment.

### How to Run

1.  **Prerequisites:**
    *   **Configure OIDC Federation:** Connect GitHub Actions to Azure without client secrets.
        *   Follow the [Azure OIDC Setup Guide](https://learn.microsoft.com/en-us/azure/developer/github/connect-from-azure?tabs=azure-portal%2Clinux#create-an-azure-active-directory-application-and-service-principal).
    *   **Add GitHub variables (corporate Azure subscription identity, `AZURE_*`):** repository or environment level, e.g. `gh variable set AZURE_AUTOMATION_CLIENT_ID --body "<id>"`
        *   `AZURE_AUTOMATION_CLIENT_ID` (The Application ID of the `github-deploy` managed identity / service principal)
        *   `AZURE_TENANT_ID` (corporate tenant)
        *   `AZURE_SUBSCRIPTION_ID`

        For backward compatibility the workflows fall back to secrets named `AZURE_CLIENT_ID`, `AZURE_TENANT_ID` and `AZURE_SUBSCRIPTION_ID` if the variables are empty. The personal-tenant `ENTRA_*` variables below are separate and unrelated to these.
    *   **Required Permissions (Crucial):**
        The Service Principal used by GitHub Actions must have the following permissions to run the self-healing scripts:
        1.  **Subscription:** `Contributor` (To create Resource Groups and resources).
        2.  **Subscription** or **Key Vault:** `Key Vault Contributor` (To purge soft-deleted Key Vaults).
        The deployment identity needs no Entra ID / Graph permissions.

2.  **Trigger:**
    *   Push changes to the `infra/` folder on the `main` branch.
    *   Or run manually via the **Actions** tab -> **Provision Azure Infrastructure** -> **Run workflow**.

### Entra app registration (personal tenant)

The Azure resources live in the corporate tenant, but the sign-in app registration (`memo-<environment>`, multi-tenant + personal accounts, authority `common`) lives in a **separate personal tenant**. The pipeline creates and updates it there, authenticating with a dedicated *automation* app registration through GitHub OIDC (no stored secret). Order of operations:

1.  Deploy the infra in the corporate subscription (yields the container app URL).
2.  Log in to the personal tenant (separate Azure CLI config dir, so the corporate session is untouched) and idempotently find-or-create `memo-<environment>` (`AzureADandPersonalMicrosoftAccount`, token version 2), set the redirect URIs `https://<app-url>` and `https://<app-url>/login/oauth2/code` (this replaces any other redirect URIs), and create a client secret `memo-pipeline` (1 year) **only** for a new app, when no valid (>30 days) `memo-pipeline` secret exists, or when the workflow is run manually with `rotate_secret` enabled.
3.  Re-run the Bicep deployment with the client ID/secret, which writes `AzureAd:ClientId` and the Key Vault reference `AzureAd:ClientSecret`, then restart the container app. A secret that is not rotated stays in Key Vault; after the Key Vault was recreated, run the workflow with `rotate_secret`.

The app cannot sign in (and fails its startup validation) until step 3 has run once, so the first deploy ends with a restart that fixes this.

#### One-time bootstrap in the personal tenant

```bash
az login --tenant <personal-tenant-id> --allow-no-subscriptions

# 1. Automation app registration + service principal
AUTO_APP_ID=$(az ad app create --display-name memo-automation --sign-in-audience AzureADMyOrg --query appId -o tsv)
AUTO_OBJECT_ID=$(az ad app show --id $AUTO_APP_ID --query id -o tsv)
az ad sp create --id $AUTO_APP_ID

# 2. Graph application permission Application.ReadWrite.OwnedBy + admin consent
az ad app permission add --id $AUTO_APP_ID --api 00000003-0000-0000-c000-000000000000 \
  --api-permissions 18a4783c-866b-4cc7-a460-3d5e5662c884=Role
az ad app permission admin-consent --id $AUTO_APP_ID

# 3. Federated credentials (immutable-ID subject format), one per GitHub environment
for ENV in production development; do
  az ad app federated-credential create --id $AUTO_OBJECT_ID --parameters "{
    \"name\": \"github-$ENV\",
    \"issuer\": \"https://token.actions.githubusercontent.com\",
    \"subject\": \"repo:MichRacz00@48284564/dotnet-memo@1500408989:environment:$ENV\",
    \"audiences\": [\"api://AzureADTokenExchange\"]
  }"
done

az account show --query tenantId -o tsv   # -> ENTRA_TENANT_ID
echo $AUTO_APP_ID                         # -> ENTRA_AUTOMATION_CLIENT_ID
```

`Application.ReadWrite.OwnedBy` lets the automation app create app registrations (it becomes their owner) and manage only those. If you pre-create `memo-production` / `memo-development` yourself, make `memo-automation` an owner instead (`az ad app owner add --id <app-object-id> --owner-object-id <automation-sp-object-id>`).

Then add these as GitHub **variables** (they are identifiers, not secrets) at environment or repository level. The workflow also accepts secrets of the same name if the variable is empty.

*   `ENTRA_TENANT_ID`: the personal tenant ID.
*   `ENTRA_AUTOMATION_CLIENT_ID`: the client ID of `memo-automation`.

```bash
# per environment
for ENV in production development; do
  gh variable set ENTRA_TENANT_ID --env $ENV --body "<personal-tenant-id>"
  gh variable set ENTRA_AUTOMATION_CLIENT_ID --env $ENV --body "<automation-app-client-id>"
done
# or once for the whole repository
gh variable set ENTRA_TENANT_ID --body "<personal-tenant-id>"
gh variable set ENTRA_AUTOMATION_CLIENT_ID --body "<automation-app-client-id>"
```

(plus the `AZURE_AUTOMATION_CLIENT_ID`, `AZURE_TENANT_ID`, `AZURE_SUBSCRIPTION_ID` variables for the corporate Azure login: `AZURE_*` = corporate subscription, `ENTRA_*` = personal tenant).

#### Fallback: manual app registration

If the `ENTRA_TENANT_ID` / `ENTRA_AUTOMATION_CLIENT_ID` variables (or secrets) are not set, the workflow uses the environment secrets `APP_CLIENT_ID` and `APP_CLIENT_SECRET` (failing with a clear error if they are missing). Create the registration by hand (supported account types: any organizational directory and personal Microsoft accounts, token version 2) and add the redirect URIs listed in the deploy job summary.

### Application deployment (Publish and Release)

On every push to `main`, `publish-and-release.yml` builds and tests the app, pushes `ghcr.io/<repo>` tagged with the release version, the commit SHA and `latest`, then its `deploy` job (environment `production`, same `AZURE_*` variables) runs `az containerapp update --image ghcr.io/<repo>:<sha>` on `memo` in `rg-production-memo`. The unique SHA tag creates a new revision that pulls the new image, and the job fails unless that revision becomes `Healthy` and `Running`. Re-running the provisioning workflow keeps the image the app currently runs instead of resetting it to `latest`.

### Bicep Structure

*   `main.bicep`: Orchestrator (Subscription Scope).
*   `modules/config.bicep`: App Configuration & Key Vault.
*   `modules/database.bicep`: Cosmos DB & Secret registration.
*   `modules/storage.bicep`: Storage Account & Blob Service.
*   `modules/app.bicep`: Container App & Environment variables.
*   `modules/permissions.bicep`: RBAC Role Assignments (using stable UUID generation).

## Application (.NET 10)

ASP.NET Core minimal-API app in `src/MemoApp` (static front-end in `src/MemoApp/wwwroot`), tests in `tests/MemoApp.Tests`.

```
dotnet build MemoApp.slnx
dotnet test MemoApp.slnx
dotnet run --project src/MemoApp   # needs AZURE_APP_CONFIG_ENDPOINT and ENVIRONMENT (env vars or a local .env file) and `az login`
docker build -t memo .
```

Deleting notes: drag any note onto the recycle bin (bottom-left) and release. While over the bin the note crumples into a paper ball; the folds and facet shading come from one reusable overlay, `wwwroot/dashboard/crumple-mask.svg`, layered over the note (black/white alpha, so it works on light and coloured notes) via `.note::after` in `sticky-notes.css`. Any new note type only needs the shared `.note` class to get the effect, with no per-type work.

Website background: every page (login and dashboard) uses the semi-erased whiteboard image `wwwroot/images/default-background.png` as its base background via `wwwroot/index.css`; a user's uploaded custom background (`GET /ui/background`) overrides it on the dashboard.

At startup the app loads settings from **Azure App Configuration** (keys without a label, overridden by the `ENVIRONMENT` label; Key Vault references are resolved). Settings are bound to validated, strongly-typed options (fail-fast at startup): `AzureAd:ClientId`, `AzureAd:ClientSecret` (Key Vault reference), `AzureAd:TenantId`, `AzureAd:PostLogoutRedirectUri`, `KeyVault:Endpoint`, `Cosmos:Endpoint` (optional `Cosmos:Database`, `Cosmos:Container`), `Storage:BlobEndpoint` and `Upload:MaxRequestSizeBytes`. Bootstrap env vars are `AZURE_APP_CONFIG_ENDPOINT` and `ENVIRONMENT`. Sign-in uses Entra ID OpenID Connect (callback `/login/oauth2/code`).