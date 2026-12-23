# Memo

[![Build](https://github.com/MichRacz00/dotnet-memo/actions/workflows/build.yml/badge.svg)](https://github.com/MichRacz00/dotnet-memo/actions/workflows/build.yml)
[![Provision Azure Infrastructure](https://github.com/MichRacz00/dotnet-memo/actions/workflows/create-azure-resources.yml/badge.svg)](https://github.com/MichRacz00/dotnet-memo/actions/workflows/create-azure-resources.yml)
[![Publish and Release](https://github.com/MichRacz00/dotnet-memo/actions/workflows/publish-and-release.yml/badge.svg)](https://github.com/MichRacz00/dotnet-memo/actions/workflows/publish-and-release.yml)

A sticky-note memo board: sign in, pin notes on a whiteboard, drag them around and throw them in the recycle bin.

### Deployed environments

<!-- environments:start (updated automatically by create-azure-resources.yml) -->
| Environment | URL |
|---|---|
| Production | <https://memo.jollystone-dae2ab80.polandcentral.azurecontainerapps.io> |
| Development | <https://memo.orangesea-208c46aa.polandcentral.azurecontainerapps.io> |
<!-- environments:end -->

## Features

- **Login** with Microsoft Entra ID (work, school or personal accounts).
- **Notes**: create a *Sticky Note* or a larger *Notepad* with a title and content, and drag them anywhere on the board. Positions are saved per user.
- **Multiple boards**: notebook-style tabs on the left edge switch between your boards (each tab shows the first letter of the board name; the title is in its tooltip; double-click the selected tab to rename). The "+" tab at the bottom creates a board and the selected non-default tab has a delete button (with confirmation; deletes the board's notes). The default board cannot be deleted (409). and the last board you used is remembered. Notes created before boards existed are moved to an automatically created default board. API: `GET/POST /boards`, `PATCH/DELETE /boards/{id}`, `POST /boards/{id}/cleanup`, `GET /memo/all?boardId=`.
- **Recycle bin delete**: drag a note onto the recycle bin (bottom-left) and release. The note crumples into a paper ball while it is over the bin.
- **Whiteboard background**: every page uses a semi-erased whiteboard image by default; use *Change Background* to upload your own image (up to 10 MB by default), which replaces it on the current board only. Backgrounds are per board (`?boardId=` on `/ui/background`, default board when omitted): new boards start with the default look, the default board keeps your earlier upload, and deleting a board removes its background.

## Tech stack

- **.NET 10** ASP.NET Core minimal API serving a static HTML/CSS/JavaScript front end (`src/MemoApp/wwwroot`)
- **Azure Cosmos DB** for notes (the key is read from Key Vault)
- **Azure Blob Storage** for custom backgrounds
- **Microsoft Entra ID** OpenID Connect sign-in
- **Azure App Configuration** and **Key Vault** for settings and secrets
- **Azure Container Apps** hosting, provisioned with **Bicep** and deployed with **GitHub Actions**

## Getting started

Prerequisites: the .NET 10 SDK, the Azure CLI, and access to an Azure environment that has been provisioned (see [Deployment](#deployment)).

1. Sign in so `DefaultAzureCredential` can reach Azure: `az login`.
2. Make sure your account has these roles on the target environment's resources:
   - **App Configuration Data Reader** on the App Configuration store
   - **Key Vault Secrets User** on the Key Vault
   - **Storage Blob Data Contributor** on the storage account
3. Provide the two bootstrap settings, either as environment variables or in a `.env` file inside `src/MemoApp` (the app reads `.env` from its working directory, and the file is git-ignored):

   ```
   AZURE_APP_CONFIG_ENDPOINT=https://<your-app-config>.azconfig.io
   ENVIRONMENT=development
   ```

   `ENVIRONMENT` selects the App Configuration label (`development` or `production`) that overrides the unlabelled values.
4. Run the app from `src/MemoApp`:

   ```
   dotnet run --project src/MemoApp
   ```

All other settings (Entra client ID and secret, Cosmos and Storage endpoints, upload limit, ...) are loaded from App Configuration and validated at startup, so the app fails fast when something is missing. Sign-in uses the callback `/login/oauth2/code`.

### Testing mode

With the ASP.NET environment set to `Testing`, the app replaces Azure and Entra ID with fakes and needs no Azure access. The integration tests use this mode.

## Project structure

```
src/MemoApp/            ASP.NET Core app
  Config/               App Configuration source, typed and validated options
  Memos/                Memo and Board models, Cosmos repository, /memo and /boards endpoints
  Security/             Entra authentication and protected paths
  Ui/                   /ui endpoints (custom background upload and download)
  wwwroot/              Login page, dashboard, styles, scripts, images
tests/MemoApp.Tests/    Unit and endpoint tests (with fakes)
infra/                  Bicep templates (main.bicep + modules/)
docs/deployment.md      Infrastructure, Entra app registration and pipelines
.github/workflows/      build, provision, publish-and-release, enforce-version
Dockerfile              Container image
```

## Testing

```
dotnet build MemoApp.slnx
dotnet test MemoApp.slnx
```

## Deployment

Two GitHub Actions workflows handle delivery, for the `production` (`main` branch) and `development` (any other branch) environments. After each successful provisioning run, the `update-readme` job writes the environment's URL into the README table on `main` (Production row for `main`, Development row otherwise), retrying with a rebase if `main` moved:

- **Provision Azure Infrastructure** (`create-azure-resources.yml`) deploys the Bicep templates (resource group, Key Vault, App Configuration, Cosmos DB, Storage, Container App with managed identity and role assignments), creates or updates the Entra app registration, and updates the table of environment URLs above. It runs on pushes that touch `infra/` or the workflow, or manually.
- **Publish and Release** (`publish-and-release.yml`) builds and tests the app, pushes the image to `ghcr.io` and restarts the Container App. Runs from `main` release and deploy to `production` (image `:latest`); runs from any other branch (push or manual *Run workflow*) deploy to `development` (image `:development`, no release).

Required GitHub variables (corporate Azure login `AZURE_AUTOMATION_CLIENT_ID`, `AZURE_TENANT_ID`, `AZURE_SUBSCRIPTION_ID`; personal-tenant `ENTRA_TENANT_ID`, `ENTRA_AUTOMATION_CLIENT_ID`), the one-time Entra bootstrap and the pipeline details are in [docs/deployment.md](docs/deployment.md).

To build the container image locally: `docker build -t memo .`

## Design language

The UI follows a whiteboard-office design language (tokens, components, how to add note types): see [docs/design-language.md](docs/design-language.md).

## Third-party notices

See [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
- **Clean up notes**: the button in the top right cascades the active board's notes, separately for sticky notes and big sheets (the "Notepad" type). Sticky notes start at 20% / 20% of the screen and step +3.5% right and down; big sheets form a tighter, steeper cascade at the upper right (start 62% / 8%, +1.5% right, +4.5% down, left edge capped so the sheet stays on screen). The first note of each type is on top. The server computes and saves the coordinates (`POST /boards/{id}/cleanup` with `{ "width", "height" }` = viewport in pixels, 1..20000; 204, 404 for unknown/foreign boards; order per type = order of `GET /memo/all`), then the page reloads the notes from `GET /memo/all?boardId=`.
