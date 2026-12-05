# CLI evolution: AI compute environments

**Status:** implemented in source on 2026-12-05. This is the next stage after the 0.5.0
fabric/planning slice. It is not a release announcement.

## 1. Audit of the existing implementation

The `zipcloud` CLI is a Rust `clap` binary in `core/`. It is a native `ureq`/rustls HTTP client
with no shell-outs to `curl`. The existing structure was preserved:

- `core/src/main.rs` defines the command tree and global flags.
- `core/src/commands.rs` dispatches commands and renders text output.
- `core/src/api.rs` owns the HTTP client and typed contracts.
- `core/src/output.rs` owns titles, tables, status colors, JSON mode and error rendering.

Before this change the CLI covered:

| Area       | Commands                                                                   |
| ---------- | -------------------------------------------------------------------------- |
| Connection | `status`, `health`, `providers`, `auth`, `usage`, `version`, `completions` |
| Machines   | `machines list`, `get`, `start`, `stop`                                    |
| Jobs       | `jobs list`, `submit`, `cancel`, `retry`                                   |
| Compute    | `compute contracts`, `capacity`, `plans`, `plan`                           |

The control plane already exposed durable `compute_plans` and a measured fabric. The AvanT
integration was real:

- `AvanTComputeProbe` runs `avant fabric --json` and `avant plan --json` without a shell.
- `ComputePlanner` persists feasible and rejected decisions.
- `AvanTRunner` runs `avant run --json` for the bounded `cpu-matmul` workload.
- `JobExecutor` is opt-in through `ZIPCLOUD_JOB_EXECUTION`.

The audit found these gaps:

1. There was no durable AI environment resource. A plan was not tied to a reusable configuration.
2. Jobs could not target an AvanT environment; they required a machine allocation.
3. The CLI could not inspect one job or its measured execution report.
4. Accelerator, memory and distributed capabilities were only visible in the full capacity view.
5. AvanT plan requests did not carry workload or framework identity, so the configuration layer
   could not reject an unsupported workload itself.

## 2. Implemented stage

### 2.1 AvanT plan is workload-aware

`avant plan` now accepts `--workload` and `--framework`. Defaults preserve the previous behavior:
`cpu-matmul` and `native-cli`. The planner rejects unsupported values with explicit reasons and
emits `selected_backend` when a feasible plan selects the CPU backend. This is an additive change
inside `avant.plan/v1`; existing JSON consumers keep working.

### 2.2 Durable AI environments

The control plane now stores `ai_environments` in SQLite. An environment contains:

- tenant, name and lifecycle status (`configured` or `rejected`);
- workload and framework identity;
- CPU cores, host memory, artificial accelerator units, GPU count and VRAM;
- training parameters (`matrix_size`, `threads`);
- the last AvanT plan id, decision reasons and raw plan JSON;
- created, updated and validated timestamps.

Creating or validating an environment runs a real AvanT plan. A rejected request is recorded,
not silently accepted. An environment is a configuration record, not a reservation.

### 2.3 Environment-linked execution

`jobs` now carry an optional `environment_id`. A job linked to a configured environment is
executed by the same opt-in executor through AvanT's `cpu-matmul` runtime. The executor uses the
environment's CPU, memory, matrix and thread settings, stores the measured
`avant.execution/v1` report and charges `$0.00` in the coordination layer.

An environment cannot be deleted while it has queued or running jobs.

### 2.4 CLI surface added

| Command                                 | Real operation                                         |
| --------------------------------------- | ------------------------------------------------------ |
| `zipcloud env create ...`               | Persists an environment and runs `avant plan`.         |
| `zipcloud env list`                     | Reads tenant-scoped environments from SQLite.          |
| `zipcloud env show <id>`                | Reads one environment and its last plan decision.      |
| `zipcloud env validate <id>`            | Runs a fresh `avant plan` and updates the decision.    |
| `zipcloud env run <id>`                 | Queues a real training job linked to the environment.  |
| `zipcloud env delete <id>`              | Deletes an environment when no job is active.          |
| `zipcloud jobs get <id>`                | Reads one job and its measured execution report.       |
| `zipcloud jobs list --environment <id>` | Filters jobs by environment.                           |
| `zipcloud compute accelerators`         | Reads accelerator pools and device memory from AvanT.  |
| `zipcloud compute memory`               | Reads host and device memory domains from AvanT.       |
| `zipcloud compute distributed`          | Reads distributed, reservation and cancellation flags. |

All new commands call the control plane. The control plane calls AvanT for planning and execution.
No command fabricates capacity or success.

## 3. Capability matrix

| Capability                           | Status                    | Interface                                    | Boundary                                     |
| ------------------------------------ | ------------------------- | -------------------------------------------- | -------------------------------------------- |
| Create AI environments               | Implemented               | `env create`, `POST /environments`           | Durable configuration, not a lease           |
| Configure CPU and host memory        | Implemented               | `env create`, `avant plan`                   | Bounded by measured host snapshot            |
| Artificial GPU abstraction           | Implemented fail-closed   | `compute accelerators`, `--gpu-count`        | Zero capacity until a real backend exists    |
| Virtual/device memory                | Inspected and fail-closed | `compute memory`, `--vram-mb`                | Host RAM is never reported as VRAM           |
| Inspect available resources          | Implemented               | `compute capacity`, `memory`, `accelerators` | Read-only measured snapshot                  |
| AI training environments             | Implemented               | `env create`, `env run`                      | Only `cpu-matmul` with `native-cli`          |
| Monitor execution                    | Implemented               | `jobs get`, `jobs list`                      | Real `avant.execution/v1` report             |
| Distributed workloads                | Not implemented           | `compute distributed`                        | Reports unavailable; no multi-node scheduler |
| Environment configuration and status | Implemented               | `env show`, `env list`                       | `configured` or `rejected`                   |
| Connect to ZipCloud                  | Implemented               | `status`, `auth`, global `--api`             | Existing bearer-token flow                   |
| Tensor execution                     | Limited                   | `cpu-matmul` only                            | No general tensor runtime                    |
| Resource aggregation                 | Implemented read-only     | `compute capacity`                           | Logical pools do not add physical capacity   |
| Network-aware computation            | Not implemented           | `compute distributed`                        | No transport or collectives                  |
| Reservations and cancellation        | Not implemented           | `compute distributed`                        | Plans and jobs are advisory/queue records    |
| PyTorch/CUDA compatibility           | Not claimed               | `compute contracts`                          | Adapter is `proposed`                        |

## 4. Backward compatibility

- Existing CLI commands and flags keep their meaning.
- `jobs submit --profile` remains supported. `--environment` is an alternative target.
- `compute capacity` keeps its output and accepts the `compute resources` alias.
- Existing SQLite databases are migrated with additive columns and tables.
- `avant.plan/v1` gains fields without a schema major change; defaults preserve old requests.
- Rejected plans and environments continue to exit `6`.

## 5. Verification

- AvanT: `ctest --test-dir build/dev` passes 13/13.
- ZipCloud control plane: 62 .NET tests pass.
- ZipCloud CLI: 10 Rust tests pass; `cargo fmt` clean.
- Live end-to-end: authenticated, created a configured environment, rejected GPU and artificial
  accelerator environments with exit `6`, revalidated, queued an environment training job,
  observed a completed `avant.execution/v1` report with checksum and utilization, then deleted
  the environment.

## 6. Next justified gates

1. Real accelerator backend with a test kernel and measured device memory.
2. Reservation lease with expiry and release.
3. Cancellation and timeout across the process boundary.
4. Node telemetry with a measured source, not a fabricated fallback.
5. At least one framework adapter with a compatibility matrix.
6. Multi-node placement only after transport and collectives are real.
7. Tenant quotas, rate limits and audit logs for free access.
