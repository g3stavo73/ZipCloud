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
7. Jobs are persisted queue records. When `ZIPCLOUD_JOB_EXECUTION=true`, a
   background executor claims one queued job at a time, resolves a running
   allocation for its profile, runs `avant run --json` through a bounded child
   process, and stores the `avant.execution/v1` report in `jobs.result_json`.
   Without the flag, jobs remain queued. Cancelling a job while AvanT is
   running preserves the cancelled status; killing the child process is still
   open.
8. The AI-native path is separate from machine rental. `GET /compute/capacity`
   runs `avant fabric --json` through `AvanTComputeProbe`, validates
   `avant.fabric/v1` and returns measured CPU/accelerator pools and memory
   domains. `POST /compute/plans` validates a workload request, rejects
   unsupported workloads/frameworks/accelerator units, or asks AvanT for an
   `avant.plan/v1` decision and stores it in `compute_plans`. A plan is not a
   job and does not reserve capacity.
9. Native modules (C++) are intended for Unreal / GPU work; the current
   `gpu_summary` function is a stub.
10. Python scripts provision, benchmark and help train models; they are
    scaffolds today.
11. Stopping an allocation asks the original provider to release it and marks
    the allocation stopped.
12. The `zipcloud` Rust CLI (`core/`) is a first-class client of the same API.
    It authenticates with a bearer token or `ZIPCLOUD_TOKEN`, supports JSON
    output and documented exit codes, and keeps compute planning fail-closed:
    a rejected plan exits 6 and is never reported as success.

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
- `GET /usage` → last 14 days, computed from allocation intervals
- `GET /compute/contracts` → supported workloads, frameworks and AvanT contracts
- `GET /compute/capacity` → validated `avant.fabric/v1` as typed JSON, or `503`
- `GET /compute/plans`, `GET /compute/plans/{id}` → durable planning decisions
- `POST /compute/plans` → validate and plan a workload request

Jobs and usage are durable control-plane endpoints. The dashboard loads them
after sign-in and posts dispatch, cancel and retry actions back to the API. Job
results include `resultJson` when the AvanT executor is enabled. The Rust CLI
uses the same contract; see [cli.md](cli.md).

## Storage

SQLite is the current persistence layer. `ZIPCLOUD_DB` selects the path; the
schema is created on startup and `jobs.result_json` is added by a migration for
existing databases. `compute_plans` stores tenant-scoped planning decisions,
reasons and raw AvanT plan JSON. It is separate from `jobs` on purpose. The next production step is PostgreSQL plus a durable queue,
object storage for datasets/checkpoints and an OCI registry.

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

Control plane 0.5.0: SQLite-backed allocations, jobs, users, refresh tokens and
compute plans; Microsoft and Google OIDC login; JWT access tokens; rotating
refresh tokens; provider health checks and automatic failover of running
allocations. RunPod and Lambda Cloud are real REST adapters, while the default
remains a local development stub. The AI-native path reads `avant.fabric/v1`
and persists `avant.plan/v1` decisions; an opt-in AvanT executor runs the
bounded CPU workload and stores the versioned report. RBAC, GPU execution,
reservations, cancellation, distributed scheduling, object storage and audit
logging remain open. See [ai-native-architecture.md](ai-native-architecture.md).
