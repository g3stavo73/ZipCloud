# ZipCloud architecture

## Flow

1. User opens the dashboard (Angular 22 + TypeScript, `dashboard/`).
2. The sign-in screen calls `GET /auth/config` and offers Microsoft or Google.
   `/auth/login/{provider}` starts the OIDC code + PKCE flow; the callback
   maps the external subject to a tenant-scoped user and sets an HttpOnly
   refresh cookie.
3. The dashboard exchanges the refresh cookie at `POST /auth/refresh` for a
   short-lived HS256 JWT. It keeps the JWT in session storage and sends
   `Authorization: Bearer …` on API calls. A route guard sends signed-out
   users back to `/login`.
4. The dashboard calls the control plane (C# API, `control/`, port 5080)
   through the `/api` proxy, or directly at `http://localhost:5080`.
   It calls `GET /health`, `GET /machines` and `GET /providers`; if any fail it
   falls back to demo data.
5. Control plane creates a tenant-scoped allocation and asks
   `ProviderRegistry` to provision it. Providers are tried in the order in
   `ZIPCLOUD_PROVIDERS`; an unconfigured or unhealthy adapter is skipped, and a
   failed attempt marks it unavailable for 30 seconds before the next adapter
   is tried.
6. The allocation is persisted in SQLite before and after the provider call,
   so a control-plane restart does not lose the fleet. A background reconciler
   checks running instances. If an instance is gone, or its provider fails two
   health checks, it stops the old instance when possible, provisions a
   replacement on the next healthy adapter and records the failover.
7. Jobs are persisted queue records. A scheduler and node agent that execute
   them are not implemented yet.
8. Native modules (C++) are intended for Unreal / GPU work; the current
   `gpu_summary` function is a stub.
9. Python scripts provision, benchmark and help train models; they are
   scaffolds today.
10. Stopping an allocation asks the original provider to release it and marks
    the allocation stopped.

## API contract (control plane ↔ dashboard)

Profiles are catalogue SKUs; allocations are running tenant resources. The
dashboard maps an allocation to its profile by `profileId`, not by the
allocation id.

- `GET /health` → `{ service, status, version, providers, authRequired }`
- `GET /auth/config`, `GET /auth/login/{provider}`, `GET /auth/callback/{provider}`
- `POST /auth/dev-login`, `POST /auth/refresh`, `POST /auth/logout`, `GET /auth/me`
- `GET /providers` → adapter health, last check, last error
- `GET /profiles`
- `GET /machines` → active `AllocationDto[]`; `?all=true` includes inactive
- `GET /machines/{id}`
- `POST /machines/start?profile=<id>[&name=…]` → creates an allocation
- `POST /machines/stop?id=<allocationId>` → stops one allocation
- `POST /machines/stop?all=true` → explicitly stops every active allocation
- `POST /machines/{id}/stop`
- `GET /jobs`, `POST /jobs`, `POST /jobs/{id}/cancel`, `POST /jobs/{id}/retry`
- `GET /usage` → last 14 days

Jobs and usage are durable control-plane endpoints. The dashboard loads them
after sign-in and posts dispatch, cancel and retry actions back to the API.

## Storage

SQLite is the current persistence layer. `ZIPCLOUD_DB` selects the path; the
schema is created on startup. The next production step is PostgreSQL plus a
durable queue, object storage for datasets/checkpoints and an OCI registry.

## Security

- Microsoft and Google OIDC login with PKCE; Google and Microsoft client
  secrets stay in the control plane.
- Access tokens are HS256 JWTs (one hour by default). Refresh tokens are random
  384-bit values stored only as SHA-256 hashes, rotated on every refresh and
  delivered as HttpOnly, SameSite=Lax cookies.
- `ZIPCLOUD_API_KEY` remains an optional service-to-service credential via
  `X-API-Key`; the smart scheme picks it when the header is present.
- `ZIPCLOUD_TENANT_ID` scopes allocations, jobs, users and refresh tokens.
- `ZIPCLOUD_CORS_ORIGINS` restricts browser origins and allows credentials for
  the refresh cookie.
- The dashboard keeps access tokens in session storage, never refresh tokens.
- There is no RBAC, network-layer tenant isolation, secret manager or audit log
  yet. Do not expose the control plane publicly without TLS and a reverse proxy.

## Profiles

| id            | gpu      | vram  | cpu     | ram    | $/h  | region       |
| ------------- | -------- | ----- | ------- | ------ | ---- | ------------ |
| `gpu-rtx4090` | RTX 4090 | 24 GB | 16 vCPU | 64 GB  | 0.69 | eu-west-1    |
| `gpu-rtx3090` | RTX 3090 | 24 GB | 12 vCPU | 48 GB  | 0.44 | eu-west-1    |
| `gpu-a100-80` | A100 SXM | 80 GB | 32 vCPU | 128 GB | 1.89 | eu-central-1 |
| `cpu-build`   | No GPU   | 0     | 32 vCPU | 128 GB | 0.19 | eu-west-1    |

## Status

Control plane 0.4.0: SQLite-backed allocations, jobs, users and refresh tokens;
Microsoft and Google OIDC login; JWT access tokens; rotating refresh tokens;
provider health checks and automatic failover of running allocations. RunPod and
Lambda Cloud are real REST adapters, while the default remains a local
development stub. RBAC, scheduling,
execution, object storage and audit logging remain open.
