# HookBridge

HookBridge is a tenant-scoped event ingestion API and outbound webhook delivery dashboard.

## Run locally

1. Open `database/ssms_scripts.sql` in SSMS and execute it to create the `HookBridge` database and schema.
2. The checked-in local configuration targets `SAURABH\\SQLEXPRESS` and uses Windows Authentication, matching the SSMS connection. If you use a different SQL Server, update `ConnectionStrings:Default` in `HookBridge.API/appsettings.json`. Set a private JWT signing key of at least 32 characters before deployment; for local overrides, use ASP.NET Core user secrets or environment variables such as `ConnectionStrings__Default` and `Jwt__Key`.
3. Start the API with `dotnet run --project HookBridge.API`.
4. In another terminal, run `npm.cmd install` and `npm.cmd run dev` from `hookbridge-client` (or `npm.cmd run dev` from the repository root).
5. Open `http://localhost:5173`, register a workspace, create an API key, then configure an endpoint.

The Vite client defaults to `http://localhost:5080`; set `VITE_API_URL` if the API runs on another origin. CORS allows `http://localhost:5173` by default. SQL Server must be available before API requests can run.

## Build

- `dotnet build HookBridge.API/HookBridge.API.csproj`
- `npm.cmd --prefix hookbridge-client run build`

The SSMS script and the EF Core `InitialCreate` migration provide the initial schema. The API targets .NET 8 and has major runtime roll-forward enabled so it can start on this machine's installed .NET 10/11 runtime.

For an existing database created before password reset was added, run `database/password_reset_upgrade.sql` once in SSMS. Configure SMTP before using forgot-password: set `Email:SmtpHost`, `Email:From`, and, if required, `Email:Username` / `Email:Password` through ASP.NET Core user secrets or environment variables. The reset email contains a single-use link valid for 30 minutes.

The public landing page is `/`. Sign-in and registration lead into the protected dashboard at `/dashboard`; its sections are `/dashboard/api-keys`, `/dashboard/endpoints`, `/dashboard/deliveries`, and `/dashboard/docs`.

## Advanced feature configuration

For an existing installation, apply these idempotent scripts in order:

1. `database/platform_features_upgrade.sql`
2. `database/advanced_features_upgrade.sql`

The current local HookBridge database has both upgrades applied. Configure OAuth providers with `OAuth:google` and/or `OAuth:microsoft` values for `AuthorizationEndpoint`, `TokenEndpoint`, `UserInfoEndpoint`, `ClientId`, `ClientSecret`, `RedirectUri`, and optional `Scopes`. Configure `Billing:CheckoutUrl` with your checkout provider before enabling paid checkout. SMTP settings are required for email invitations and email alerts.

The built-in CLI uses Node.js without additional packages:

```powershell
node .\tools\hookbridge.mjs send order.created --key hb_live_your_key --data '{"orderId":"ord_123"}'
node .\tools\hookbridge.mjs deliveries --token your_access_token
node .\tools\hookbridge.mjs replay delivery-guid --token your_access_token
```

Set `HOOKBRIDGE_URL`, `HOOKBRIDGE_API_KEY`, or `HOOKBRIDGE_ACCESS_TOKEN` to provide defaults.

## Latest enterprise feature set

Apply the new schema changes in SSMS after the earlier platform and advanced upgrades:

```sql
-- Run database/enterprise_features_upgrade.sql in the HookBridge database
```

The upgrade adds endpoint templates and ownership, payload transformation and encryption metadata, delivery concurrency/order leases, annotations, incident timelines, scheduled reports, retention settings, and time-limited support grants. Configure `PayloadEncryption:Key` as a stable, random secret of at least 32 characters and back it up securely; changing it makes existing encrypted payloads unreadable. Configure `Webhook:OutboundIpRanges` with the actual egress CIDRs published by your hosting network. For mutual TLS, configure a server-side certificate ID mapping and optional password; tenant users only select the ID.

### SDKs and tests

A dependency-free Node SDK is in `sdks/node` and includes HMAC verification and Node's built-in test suite:

```powershell
node --test .\sdks\node\test\*.test.js
```

The .NET 8 client library is in `sdks/dotnet/HookBridge.Client`:

```powershell
dotnet build .\sdks\dotnet\HookBridge.Client\HookBridge.Client.csproj
```

### Docker Compose

For a local containerized stack, copy `.env.example` to `.env`, replace all example secrets with unique random values, then run:

```powershell
docker compose up --build
```

Compose starts SQL Server, initializes the base schema and all feature upgrades, then starts the API at `http://localhost:5080` and UI at `http://localhost:8081`. The database volume persists between runs. For normal local development, use SSMS against your local SQL Server, start the API with `dotnet run --project .\HookBridge.API\HookBridge.API.csproj`, then start the client with `npm.cmd --prefix .\hookbridge-client run dev`.

For production, mount the ASP.NET Data Protection key directory as durable private storage. Set DataProtection:CertificatePath and DataProtection:CertificatePassword to a mounted certificate to encrypt the key ring at rest; keep its private key and password outside source control.

## Local secrets

The committed `appsettings.json` contains no JWT or payload-encryption keys. For local development, set `ASPNETCORE_ENVIRONMENT=Development` before running; this checkout can use the ignored `HookBridge.API/appsettings.Development.json`. For a fresh clone, create that file with unique, stable values under `Jwt:Key` and `PayloadEncryption:Key` (at least 32 random characters each), or use ASP.NET Core user secrets. Never commit local settings or reuse development keys in production. Production should inject both settings through a secret manager or environment variables.


Outbound webhook targets are checked against private, loopback, link-local, and reserved addresses before endpoint creation and again at connection time. The HTTP handler pins the checked DNS result and does not follow redirects, which blocks DNS rebinding and redirect-based access to internal services. Private targets are disabled by default; enable `Webhook:AllowPrivateAddresses` only in a trusted local test environment. Mutual TLS endpoint settings use a certificate ID mapped by the operator to `WebhookCertificates:{id}:Path` and optional `WebhookCertificates:{id}:Password`, so tenant users cannot make the API read arbitrary local files.

