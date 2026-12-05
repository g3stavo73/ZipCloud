# control — C#

ZipCloud control plane API (.NET 8, minimal API).

Run:

```bash
dotnet run --project ZipCloud.Control.csproj
# listens on http://localhost:5080 by default (see Properties/launchSettings.json
# or set ASPNETCORE_URLS=http://localhost:5080)
```

The Angular dashboard proxies `/api` to `http://localhost:5080`
(`dashboard/proxy.conf.json`), so `GET /api/health` reaches `GET /health`.

## Allocation model

Profiles are catalogue SKUs. Allocations are the machines a tenant starts.
The two are deliberately separate, so one profile can have many allocations:

```json
{
  "id": "alloc-…",
  "profileId": "gpu-rtx4090",
  "name": "RTX 4090-abc123",
  "status": "running",
  "provider": "local-development",
  "providerInstanceId": "local-alloc-…",
  "region": "eu-west-1",
  "gpu": "RTX 4090",
  "vramGb": 24,
  "cpu": "16 vCPU",
  "ramGb": 64,
  "storageGb": 1024,
  "hourlyRate": 0.69,
  "createdAt": "…",
  "startedAt": "…",
  "stoppedAt": null,
  "lastError": null
}
```

`GET /machines` returns active allocations by default. `GET /machines?all=true`
includes stopped and failed allocations. The dashboard maps an allocation to
its profile by `profileId`.

## Persistence

Allocations and jobs are stored in SQLite. The database path is
`ZIPCLOUD_DB`; it defaults to `zipcloud.db` in the process working directory.
The schema is created automatically on startup. `*.db`, `*.db-shm` and
`*.db-wal` are ignored by git.

## Provider adapters and failover

The control plane talks to an `IMachineProvider` through `ProviderRegistry`.
`ZIPCLOUD_PROVIDERS` accepts a comma-separated order, for example
`runpod,local`. Each adapter reports `IsConfigured`; unconfigured adapters are
skipped.

- `local` (default) records the allocation and returns a synthetic instance id.
  It does **not** rent a real machine.
- `runpod` calls the RunPod REST API. Set `RUNPOD_API_KEY`; optionally override
  `RUNPOD_BASE_URL` and `RUNPOD_IMAGE`. Per-profile GPU ids can be set with
  `RUNPOD_GPU_<PROFILE_ID>` (for example `RUNPOD_GPU_GPU_RTX4090`).
- `lambda` calls the Lambda Cloud REST API. Set `LAMBDA_API_KEY` and
  `LAMBDA_SSH_KEY`; map each profile to a Lambda instance type with
  `LAMBDA_INSTANCE_<PROFILE_ID>` (for example
  `LAMBDA_INSTANCE_GPU_RTX4090=gpu_1x_a100_sxm4`). `LAMBDA_REGION` defaults to
  `us-west-1`.

`ProviderRegistry` tries adapters in order. A provisioning failure records the
error, marks the adapter unavailable for 30 seconds, and immediately tries the
next adapter. A background `ProviderHealthMonitor` checks every configured
adapter every 30 seconds and updates `GET /providers`. After two failed health
checks, `ProviderReconciler` inspects active allocations, stops the old instance
when possible, provisions a replacement on the next healthy adapter and updates
the allocation. Set `ZIPCLOUD_AUTO_FAILOVER=false` to disable moving existing
allocations. A failed stop still surfaces a 502 because the provider may have
leaked a machine; check the provider console before retrying.

To add a provider, implement `IMachineProvider` and register it in
`ProviderFactory.Create`. A production adapter must handle quotes,
idempotency, retries, rate limits, termination and provider-side status.

## Authentication and tenancy

All API endpoints except `/health`, `/auth/config`, `/auth/login/*`,
`/auth/callback/*`, `/auth/dev-login`, `/auth/refresh` and `/auth/logout`
require a bearer JWT or the optional service API key.

| Variable                           | Default                                       | Meaning                                                           |
| ---------------------------------- | --------------------------------------------- | ----------------------------------------------------------------- |
| `ZIPCLOUD_API_KEY`                 | unset                                         | Optional service key accepted as `X-API-Key`.                     |
| `ZIPCLOUD_JWT_KEY`                 | ephemeral random key                          | HS256 signing key. Set a stable value in production.              |
| `ZIPCLOUD_JWT_ISSUER`              | `zipcloud-control`                            | JWT `iss` claim.                                                  |
| `ZIPCLOUD_JWT_AUDIENCE`            | `zipcloud-dashboard`                          | JWT `aud` claim.                                                  |
| `ZIPCLOUD_JWT_TTL_MINUTES`         | `60`                                          | Access-token lifetime.                                            |
| `ZIPCLOUD_REFRESH_TTL_DAYS`        | `30`                                          | Refresh-token lifetime.                                           |
| `ZIPCLOUD_ALLOW_DEV_LOGIN`         | `false`                                       | Enables `POST /auth/dev-login`. Never enable in production.       |
| `ZIPCLOUD_MICROSOFT_CLIENT_ID`     | unset                                         | Enables Microsoft OIDC when paired with a secret.                 |
| `ZIPCLOUD_MICROSOFT_CLIENT_SECRET` | unset                                         | Microsoft OIDC client secret.                                     |
| `ZIPCLOUD_MICROSOFT_TENANT`        | `common`                                      | Microsoft authority tenant.                                       |
| `ZIPCLOUD_GOOGLE_CLIENT_ID`        | unset                                         | Enables Google OIDC when paired with a secret.                    |
| `ZIPCLOUD_GOOGLE_CLIENT_SECRET`    | unset                                         | Google OIDC client secret.                                        |
| `ZIPCLOUD_WEB_URL`                 | `http://localhost:4200`                       | Dashboard URL used for post-login redirects.                      |
| `ZIPCLOUD_TENANT_ID`               | `default`                                     | Tenant scope written to allocations, jobs and users.              |
| `ZIPCLOUD_CORS_ORIGINS`            | `http://localhost:4200,http://127.0.0.1:4200` | Comma-separated allowed browser origins. Credentials are allowed. |
| `ZIPCLOUD_PROVIDERS`               | `local`                                       | Ordered provider adapters: `local`, `runpod`, `lambda`.           |
| `ZIPCLOUD_AUTO_FAILOVER`           | `true`                                        | Move active allocations off unhealthy providers.                  |
| `ZIPCLOUD_DB`                      | `./zipcloud.db`                               | SQLite database path.                                             |
| `RUNPOD_API_KEY`                   | unset                                         | Enables the RunPod adapter.                                       |
| `LAMBDA_API_KEY`                   | unset                                         | Lambda Cloud API key.                                             |
| `LAMBDA_SSH_KEY`                   | unset                                         | Lambda SSH key name(s), comma-separated.                          |
| `LAMBDA_REGION`                    | `us-west-1`                                   | Lambda region used for launches.                                  |

### OIDC flow

1. The dashboard opens `/auth/login/microsoft` or `/auth/login/google`.
2. The control plane redirects to the provider with PKCE and an OIDC state.
3. The provider returns to `/auth/callback/{provider}`.
4. The callback maps the external subject to a tenant-scoped `users` row, sets
   an HttpOnly `zipcloud_refresh` cookie and redirects to the dashboard.
5. The dashboard calls `/auth/refresh`; the API rotates the refresh token and
   returns a signed JWT plus the user profile.
6. The dashboard sends `Authorization: Bearer <jwt>` on API calls and refreshes
   at 80% of the token lifetime.

Refresh cookies are marked `Secure` when the request is HTTPS or
`ZIPCLOUD_WEB_URL` starts with `https://`. Use an HTTPS dashboard URL in
production so the browser never sends the refresh token over plain HTTP.

Refresh tokens are random 384-bit values. Only their SHA-256 hashes are stored
in SQLite, and rotation revokes the previous token. `POST /auth/logout` revokes
the cookie token and clears it.

### Development login

For a runnable login, JWT, refresh and logout example, use
[`../examples/auth-flow.sh`](../examples/auth-flow.sh).

Set `ZIPCLOUD_ALLOW_DEV_LOGIN=true`, then:

```bash
curl -X POST http://localhost:5080/auth/dev-login \
  -H 'Content-Type: application/json' \
  -d '{"email":"operator@example.com","name":"Operator"}'
```

The response contains `accessToken`, `expiresIn` and `user`, and sets the
refresh cookie. Use `curl -c cookies.txt` if you want to test `/auth/refresh`.

## Endpoints

- `GET /health` → `{ service, status, version, providers, authRequired }`
- `GET /auth/config` → enabled providers and whether development login is on
- `GET /auth/login/{provider}` → OIDC challenge (`microsoft` or `google`)
- `GET /auth/callback/{provider}` → OIDC callback
- `POST /auth/dev-login` with `{ email, name }` → development session
- `POST /auth/refresh` → rotates the refresh cookie, returns a new JWT
- `POST /auth/logout` → revokes the refresh token and clears the cookie
- `GET /auth/me` → current user
- `GET /providers` → adapter health and last error
- `GET /profiles`
- `GET /machines` → active `AllocationDto[]`; `?all=true` includes inactive
- `GET /machines/{id}`
- `POST /machines/start?profile=gpu-rtx4090[&name=…]` → creates an allocation
- `POST /machines/stop?id=<allocationId>` → stops one allocation
- `POST /machines/stop?all=true` → explicitly stops every active allocation
- `POST /machines/{id}/stop`
- `GET /jobs`
- `POST /jobs` with `{ name, kind, profileId, allocationId? }`; kind is
  `unreal | training | build | render`
- `POST /jobs/{id}/cancel`
- `POST /jobs/{id}/retry`
- `GET /usage` → last 14 days of `{ date, label, hours, cost, jobs }`

A stop request without `id` or `all=true` returns `400`. This replaces the
old implicit “stop everything” behavior.

## Status

0.4.0. Allocations, jobs, users and refresh tokens are durable in SQLite.
Microsoft and Google OIDC login, JWT access tokens, refresh rotation, provider
health checks and automatic failover are implemented. RunPod is a real REST
adapter; the default remains the local development stub. Jobs are durable queue
records and still do not execute. The dashboard reads and writes jobs and usage
through these endpoints, and RunPod calls need provider-side idempotency and
leak checks before production use.

## Tests

```bash
dotnet build ZipCloud.Control.csproj -warnaserror
dotnet test ../control.tests/ZipCloud.Control.Tests.csproj
```
