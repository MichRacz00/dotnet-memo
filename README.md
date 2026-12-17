
## 🚀 Infrastructure Provisioning

[![Provision Azure Infrastructure](https://github.com/MichRacz00/spring-memo/actions/workflows/create-azure-resources.yml/badge.svg)](https://github.com/MichRacz00/spring-memo/actions/workflows/create-azure-resources.yml)

This project uses a robust **GitHub Actions** workflow (`create-azure-resources.yml`) to manage the entire Azure infrastructure lifecycle. It is designed to be **idempotent** and **self-healing**, handling complex dependencies like Identity, Key Vaults, and Role Assignments automatically. Deploys a complete project environment from the ground up. The Entra ID app registration used for sign-in is **not** created by the pipeline: it lives in a separate personal tenant and is created manually once (see [Entra app registration setup](#entra-app-registration-one-time-manual-setup)).

### Workflow Architecture

The pipeline is split into three logical jobs to ensure dependencies are resolved before deployment attempts begin.

#### 1. Prerequisites Job
This job prepares the Azure environment state to prevent common deployment failures:
*   **Docker Image Resolution:** Calculates the correct `ghcr.io` image tag based on the repository.
*   **Key Vault Self-Healing:** Checks for "Soft-Deleted" Key Vaults (which block deployment) and automatically **purges** them to allow fresh creation.

#### 2. Deploy Infrastructure Job
This job validates that the `APP_CLIENT_ID` / `APP_CLIENT_SECRET` environment secrets exist, then executes **Bicep** templates at the Subscription scope:
*   **Resource Group:** Creates the target resource group.
*   **Base Infra:** Deploys Key Vault and App Configuration.
*   **Database:** Deploys Cosmos DB and saves the Master Key directly to Key Vault.
*   **Storage:** Deploys Blob Storage.
*   **Application:** Deploys the ASP.NET Core (.NET 10) Container App with **System-Assigned Managed Identity**.
*   **RBAC:** Assigns granular permissions (Data Reader, Secrets User) to the Managed Identity.
*   **Redirect URIs:** The job summary lists the app's redirect URIs to add manually to the app registration.

### Key Features

*   **Idempotency:** Safe to run multiple times. It updates existing resources or creates missing ones without duplication.
*   **Secret handling:** The Entra client secret is stored as a GitHub environment secret, passed to Bicep, and saved in **Azure Key Vault** (App Configuration holds only a Key Vault reference). It is never echoed in logs.
*   **Secure by Default:** The application uses **Managed Identity** for all backend connections (Config, Storage, Key Vault). No connection strings are passed to the container environment.

### How to Run

1.  **Prerequisites:**
    *   **Configure OIDC Federation:** Connect GitHub Actions to Azure without client secrets.
        *   Follow the [Azure OIDC Setup Guide](https://learn.microsoft.com/en-us/azure/developer/github/connect-from-azure?tabs=azure-portal%2Clinux#create-an-azure-active-directory-application-and-service-principal).
    *   **Add Repository Secrets:**
        *   `AZURE_CLIENT_ID` (The Application ID of your GitHub Service Principal)
        *   `AZURE_TENANT_ID`
        *   `AZURE_SUBSCRIPTION_ID`
    *   **Required Permissions (Crucial):**
        The Service Principal used by GitHub Actions must have the following permissions to run the self-healing scripts:
        1.  **Subscription:** `Contributor` (To create Resource Groups and resources).
        2.  **Subscription** or **Key Vault:** `Key Vault Contributor` (To purge soft-deleted Key Vaults).
        The deployment identity needs no Entra ID / Graph permissions.

2.  **Trigger:**
    *   Push changes to the `infra/` folder on the `main` branch.
    *   Or run manually via the **Actions** tab -> **Provision Azure Infrastructure** -> **Run workflow**.

### Entra app registration (one-time manual setup)

The sign-in app registration is created by hand in the personal tenant:

1.  In the Entra admin center (personal tenant) create an app registration with supported account types **Accounts in any organizational directory and personal Microsoft accounts** (`AzureADandPersonalMicrosoftAccount`; the app uses authority `common`). Set the token version to 2 (`requestedAccessTokenVersion: 2` in the manifest).
2.  Create a client secret.
3.  Add the GitHub **environment** secrets (`production` and `development`, one set each):
    *   `APP_CLIENT_ID`: the application (client) ID.
    *   `APP_CLIENT_SECRET`: the client secret value.
    The workflow fails with a clear error if either is missing.
4.  Run the workflow, then copy the redirect URIs from the deploy job summary into the registration (**Web** platform):
    *   `https://<app-url>`
    *   `https://<app-url>/login/oauth2/code`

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

At startup the app loads settings from **Azure App Configuration** (keys without a label, overridden by the `ENVIRONMENT` label; Key Vault references are resolved). Settings are bound to validated, strongly-typed options (fail-fast at startup): `AzureAd:ClientId`, `AzureAd:ClientSecret` (Key Vault reference), `AzureAd:TenantId`, `AzureAd:PostLogoutRedirectUri`, `KeyVault:Endpoint`, `Cosmos:Endpoint` (optional `Cosmos:Database`, `Cosmos:Container`), `Storage:BlobEndpoint` and `Upload:MaxRequestSizeBytes`. Bootstrap env vars are `AZURE_APP_CONFIG_ENDPOINT` and `ENVIRONMENT`. Sign-in uses Entra ID OpenID Connect (callback `/login/oauth2/code`).