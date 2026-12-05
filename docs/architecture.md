# ZipCloud architecture

## Flow

1. User opens the dashboard (Angular 22 + TypeScript, `dashboard/`).
2. Dashboard calls the control plane (C# API, `control/`, port 5080)
   through the `/api` proxy, or directly at `http://localhost:5080`.
   It first calls `GET /health` + `GET /machines`; if either fails it
   falls back to demo data.
3. Control plane rents a GPU machine from the provider (TODO: RunPod / Vast.ai).
4. Core agent (Rust CLI, `core/`, `zipcloud`) runs on the machine and
   dispatches the job via `POST /jobs`.
5. Native modules (C++) do the Unreal / GPU work.
6. Python scripts provision, benchmark and help train models.
7. Machine is released when the job ends, to stop the hourly cost.

## API contract (control plane ↔ dashboard)

Machine ids **are** profile ids — the dashboard maps a machine to its
profile by `machine.id`:

- `GET /health` → `{ service, status, version }`
- `GET /profiles`
- `GET /machines` → `ControlMachine[] { id, gpu, ramGb, status }`
- `POST /machines/start?profile=<id>` → 409 if already running
- `POST /machines/stop?id=<id>` (also `?profile=` / `?machineId=`,
  or `POST /machines/{id}/stop`)
- `GET /jobs`, `POST /jobs`, `POST /jobs/{id}/cancel`, `POST /jobs/{id}/retry`
- `GET /usage` → last 14 days

Jobs and usage are live endpoints in the control plane, but the
dashboard still keeps jobs/usage in local demo mode until it is
switched to call them.

## Profiles

| id            | gpu      | vram  | cpu     | ram    | $/h  | region       |
| ------------- | -------- | ----- | ------- | ------ | ---- | ------------ |
| `gpu-rtx4090` | RTX 4090 | 24 GB | 16 vCPU | 64 GB  | 0.69 | eu-west-1    |
| `gpu-rtx3090` | RTX 3090 | 24 GB | 12 vCPU | 48 GB  | 0.44 | eu-west-1    |
| `gpu-a100-80` | A100 SXM | 80 GB | 32 vCPU | 128 GB | 1.89 | eu-central-1 |
| `cpu-build`   | No GPU   | 0     | 32 vCPU | 128 GB | 0.19 | eu-west-1    |

## Status

Control plane 0.2.0: in-memory state, CORS open, provider calls TODO.
