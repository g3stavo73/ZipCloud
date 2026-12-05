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

## Provider adapter

The control plane talks to an `IMachineProvider`. The only implementation
shipped today is `local-development`, which records the allocation and returns
a synthetic provider instance id. It does **not** rent a real machine.

To add a provider, implement `IMachineProvider` and register it in
`Provider.cs` behind `ZIPCLOUD_PROVIDER`. A real adapter must handle quotes,
provisioning, termination, status, retries, idempotency and provider errors.

## Authentication and tenancy

Authentication is optional and intended for local development until the
dashboard has a proper OIDC flow.

| Variable                | Default                                       | Meaning                                                         |
| ----------------------- | --------------------------------------------- | --------------------------------------------------------------- |
| `ZIPCLOUD_API_KEY`      | unset                                         | When set, every endpoint except `/health` requires `X-API-Key`. |
| `ZIPCLOUD_TENANT_ID`    | `default`                                     | Tenant scope written to allocations and jobs.                   |
| `ZIPCLOUD_CORS_ORIGINS` | `http://localhost:4200,http://127.0.0.1:4200` | Comma-separated allowed browser origins.                        |
| `ZIPCLOUD_PROVIDER`     | `local`                                       | Provider adapter. Currently only `local` is supported.          |
| `ZIPCLOUD_DB`           | `./zipcloud.db`                               | SQLite database path.                                           |

When `ZIPCLOUD_API_KEY` is set, the dashboard cannot call the API directly
unless it sends the key. Put the dashboard behind the same authenticated
proxy/OIDC layer rather than storing a production key in browser storage.

## Endpoints

- `GET /health` → `{ service, status, version, provider, authRequired }`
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

0.3.0. Allocations and jobs are durable in SQLite. Machine start/stop uses a
provider adapter, but the shipped adapter is a local development stub; real
provider calls remain TODO. Jobs are durable queue records and still do not
execute. The dashboard still keeps jobs and usage in demo mode until it is
switched to live job endpoints.

## Tests

```bash
dotnet build ZipCloud.Control.csproj -warnaserror
dotnet test ../control.tests/ZipCloud.Control.Tests.csproj
```
