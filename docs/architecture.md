# ZipCloud architecture

## Flow

1. User opens the dashboard (Angular 22 + TypeScript, `dashboard/`).
2. Dashboard calls the control plane (C# API, `control/`, port 5080)
   through the `/api` proxy, or directly at `http://localhost:5080`.
   It first calls `GET /health` + `GET /machines`; if either fails it
   falls back to demo data.
3. Control plane creates a tenant-scoped allocation and asks the configured
   provider adapter to provision it. The shipped adapter is a local
   development stub; real provider integration is still TODO.
4. The allocation is persisted in SQLite before and after the provider call,
   so a control-plane restart does not lose the fleet.
5. Jobs are persisted queue records. A scheduler and node agent that execute
   them are not implemented yet.
6. Native modules (C++) are intended for Unreal / GPU work; the current
   `gpu_summary` function is a stub.
7. Python scripts provision, benchmark and help train models; they are
   scaffolds today.
8. Stopping an allocation asks the provider to release it and marks the
   allocation stopped.

## API contract (control plane ↔ dashboard)

Profiles are catalogue SKUs; allocations are running tenant resources. The
dashboard maps an allocation to its profile by `profileId`, not by the
allocation id.

- `GET /health` → `{ service, status, version, provider, authRequired }`
- `GET /profiles`
- `GET /machines` → active `AllocationDto[]`; `?all=true` includes inactive
- `GET /machines/{id}`
- `POST /machines/start?profile=<id>[&name=…]` → creates an allocation
- `POST /machines/stop?id=<allocationId>` → stops one allocation
- `POST /machines/stop?all=true` → explicitly stops every active allocation
- `POST /machines/{id}/stop`
- `GET /jobs`, `POST /jobs`, `POST /jobs/{id}/cancel`, `POST /jobs/{id}/retry`
- `GET /usage` → last 14 days

Jobs and usage are durable control-plane endpoints, but the dashboard still
keeps jobs/usage in local demo mode until it is switched to call them.

## Storage

SQLite is the current persistence layer. `ZIPCLOUD_DB` selects the path; the
schema is created on startup. The next production step is PostgreSQL plus a
durable queue, object storage for datasets/checkpoints and an OCI registry.

## Security

- `ZIPCLOUD_API_KEY` optionally requires `X-API-Key` on every endpoint except
  `/health`.
- `ZIPCLOUD_TENANT_ID` scopes allocations and jobs to a tenant.
- `ZIPCLOUD_CORS_ORIGINS` restricts browser origins; the default is localhost.
- There is no OIDC, RBAC, tenant isolation at the network layer, secret manager
  or audit log yet. Do not expose the control plane publicly.

## Profiles

| id            | gpu      | vram  | cpu     | ram    | $/h  | region       |
| ------------- | -------- | ----- | ------- | ------ | ---- | ------------ |
| `gpu-rtx4090` | RTX 4090 | 24 GB | 16 vCPU | 64 GB  | 0.69 | eu-west-1    |
| `gpu-rtx3090` | RTX 3090 | 24 GB | 12 vCPU | 48 GB  | 0.44 | eu-west-1    |
| `gpu-a100-80` | A100 SXM | 80 GB | 32 vCPU | 128 GB | 1.89 | eu-central-1 |
| `cpu-build`   | No GPU   | 0     | 32 vCPU | 128 GB | 0.19 | eu-west-1    |

## Status

Control plane 0.3.0: SQLite-backed allocations and jobs, tenant scoping,
optional API-key auth, restricted CORS, provider interface with a local
development stub. Real provider provisioning, scheduling, execution, object
storage and full authentication remain open.
