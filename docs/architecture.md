# ZipCloud architecture

## Flow

1. User opens the dashboard (Angular 22 + TypeScript).
2. Dashboard calls the control plane (C# API).
3. Control plane rents a GPU machine from the provider.
4. Core agent (Rust CLI) runs on the machine and dispatches the job.
5. Native modules (C++) do the Unreal / GPU work.
6. Python scripts provision, benchmark and help train models.
7. Machine is released when the job ends, to stop the hourly cost.

## Console

The console lives in `dashboard/` and is the only frontend that ships:

- Angular owns routing, the shell and the five screens.
- `ZipCloudApi` is the single data boundary. On boot it calls `GET /health` and `GET /machines`; if either
  call fails it switches to demo data and keeps working.
- React is limited to reusable widgets in `ui/`, exposed as `<zipcloud-sparkline>` and
  `<zipcloud-usage-ring>` custom elements.

### Routes

| Route       | Screen                                                          |
| ----------- | --------------------------------------------------------------- |
| `/`         | Overview: active machine, utilization, spend trend, recent jobs |
| `/machines` | Machine profiles, start/stop, fleet table                       |
| `/jobs`     | Queue, filters, dispatch modal, cancel/retry                    |
| `/billing`  | Daily spend, budget, workload mix, invoices, CSV export         |
| `/settings` | Control-plane URL, demo pin, theme, budget, exports             |

### Live vs demo

| Area                          | Source today                    |
| ----------------------------- | ------------------------------- |
| Health and machine list       | C# control plane, demo fallback |
| Machine start / stop          | C# control plane, demo fallback |
| Jobs, usage, invoices, budget | Demo data (in memory)           |

## Control plane contract

Implemented in `control/src/Program.cs`:

| Method | Path                                  | Purpose                          |
| ------ | ------------------------------------- | -------------------------------- |
| `GET`  | `/health`                             | Service name, status and version |
| `GET`  | `/machines`                           | Current machines                 |
| `POST` | `/machines/start?profile=gpu-rtx4090` | Rent a machine for a profile     |
| `POST` | `/machines/stop`                      | Release the active machine       |

Planned: `GET/POST /jobs`, `POST /jobs/:id/cancel`, `POST /jobs/:id/retry`, `GET /usage`,
`GET /billing/summary`.

## Profiles

- `gpu-rtx4090`: RTX 4090 24 GB, 64 GB RAM, 1 TB NVMe, Ubuntu 24.04
- `gpu-rtx3090`: cheaper, for smaller jobs
- `gpu-a100-80`: A100 80 GB, 128 GB RAM, 2 TB NVMe, for long-context training
- `cpu-build`: no GPU, for large builds only
