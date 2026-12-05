# AI-native ZipCloud architecture

**Status:** 0.5.0 slice plus the 2026-12-05 environment stage. The fabric is measured, planning and
environment configuration are durable, and execution is still limited to the AvanT `cpu-matmul`
workload. GPU execution, reservations, distributed scheduling and framework adapters remain open.

## 1. Product thesis

ZipCloud should not be another VM catalogue with a GPU price column. It should be an
**AI-native artificial computing cloud**:

- users ask for a workload and its constraints, not a machine type;
- the platform reads measured physical capacity before accepting work;
- logical pools describe what can be scheduled without inventing hardware;
- planning decisions are explicit, durable and explainable;
- execution is admitted only when a real backend exists;
- conventional VMs remain a fallback, not the identity of the product.

The product is free to use as a coordination and planning layer. Physical compute still costs
money. See [free-access.md](free-access.md) for the boundary between free access and real
infrastructure cost.

## 2. Non-negotiable rules

1. **Measured or unavailable.** A capacity number is either measured or explicitly unavailable.
2. **No logical capacity inflation.** A pool partitions or schedules physical capacity; it never
   adds CPUs, GPUs, RAM or VRAM.
3. **Host RAM is not VRAM.** Host-backed memory and device memory are separate domains.
4. **No silent fallback.** An accelerator request is rejected when no accelerator backend exists;
   it is never mapped to CPU without the caller asking for that mapping.
5. **Planning is not execution.** A feasible plan is not a reservation, allocation or job.
6. **Versioned contracts.** Every boundary emits a schema identifier and rejects unknown majors.
7. **Free access does not mean free physics.** The platform must show where physical cost comes
   from and bound any sponsored capacity.

## 3. Why VM-first is the wrong centre

A VM is a packaging and isolation unit. It does not know:

- whether the host has a usable accelerator backend;
- which memory domain a model can actually use;
- whether a framework adapter exists;
- whether a requested shape fits the measured host;
- which part of a request is logical scheduling versus physical capacity.

An AI-native control plane starts from the workload and the measured fabric. It can still place
that workload on a VM, a container, a bare-metal host or a future accelerator runtime. The
abstraction order is:

```text
workload + constraints
        ↓
measured fabric + policy
        ↓
durable planning decision
        ↓
admitted execution backend
        ↓
measured report
```

## 4. Implemented slice (0.5.0)

### 4.1 AvanT fabric

AvanT 0.3.0 emits `avant.fabric/v1`:

- `cpu-ai` pool over measured logical CPU threads;
- `accelerator-ai` pool with zero capacity and `available: false` when no GPU backend exists;
- `host-ai-memory` in the `host_ram` domain;
- `device-ai-memory` with zero capacity and no host-RAM substitution;
- framework adapter status (`native-cli` implemented, `pytorch` proposed);
- explicit limitations for reservations, cancellation, distributed execution and telemetry.

AvanT also emits `avant.plan/v1` for a bounded CPU/RAM/GPU request. GPU requests fail closed.

### 4.2 ZipCloud compute control plane

`AvanTComputeProbe` runs AvanT without a shell, with a bounded timeout, and validates the schema
before accepting any field. `ComputePlanner` turns a request into a durable `compute_plans` row:

- malformed request → `400`;
- unsupported workload, framework or artificial accelerator units → durable `rejected` plan;
- AvanT unavailable or invalid → `503` with no invented capacity;
- AvanT feasible/infeasible → durable `feasible`/`rejected` plan with reasons and raw plan JSON.

Endpoints:

| Method   | Path                          | Purpose                                             |
| -------- | ----------------------------- | --------------------------------------------------- |
| `GET`    | `/compute/contracts`          | Supported workloads, frameworks and AvanT contracts |
| `GET`    | `/compute/capacity`           | Proxied, validated `avant.fabric/v1` as typed JSON  |
| `GET`    | `/compute/plans`              | Tenant-scoped planning history                      |
| `GET`    | `/compute/plans/{id}`         | One durable planning decision                       |
| `POST`   | `/compute/plans`              | Validate and plan a workload request                |
| `GET`    | `/environments`               | Tenant-scoped AI environment configurations         |
| `GET`    | `/environments/{id}`          | One environment and its last AvanT decision         |
| `POST`   | `/environments`               | Create and validate an environment                  |
| `POST`   | `/environments/{id}/validate` | Re-run the AvanT plan and update the decision       |
| `POST`   | `/environments/{id}/jobs`     | Queue a training job linked to the environment      |
| `DELETE` | `/environments/{id}`          | Delete an environment with no active jobs           |
| `GET`    | `/jobs/{id}`                  | One job and its measured execution report           |

The `compute_plans` table stores the request, status, reasons, raw plan JSON and creation time.
It is deliberately separate from `jobs`: a plan is not a running workload.

### 4.3 AI environments

The `ai_environments` table stores a named, tenant-scoped AI configuration:

- workload and framework identity (`cpu-matmul`, `native-cli`);
- CPU, host-memory, artificial accelerator, GPU and VRAM requests;
- `matrix_size` and `threads` for the training runtime;
- lifecycle status (`configured` or `rejected`);
- last plan id, reasons and raw `avant.plan/v1` JSON;
- created, updated and validated timestamps.

`EnvironmentService` creates and validates environments through `ComputePlanner`, so every
decision comes from AvanT. A `configured` environment is a validated configuration, not a
reservation. `env run` queues a real training job with an `environment_id`; the opt-in executor
uses the environment's resource settings and stores the measured `avant.execution/v1` report.
Environment jobs have no machine allocation and cost `$0.00` in the coordination layer.

### 4.4 Dashboard

The **Compute** page:

- shows CPU AI units, host AI memory, accelerator availability and the AvanT contract version;
- separates compute pools, memory domains, framework adapters and limitations;
- submits a planning request and renders `feasible` or `rejected` with reasons;
- keeps a planning history;
- shows no fabricated capacity in demo mode.

## 5. Request lifecycle

```text
Dashboard
   │  POST /compute/plans
   ▼
ComputePlanner ── validate shape and support ──► rejected plan (durable)
   │
   │ supported
   ▼
AvanTComputeProbe
   │  avant plan --cpu-cores N --ram-mb N --gpu-count N --vram-mb N --json
   ▼
AvanT measured snapshot
   │  avant.plan/v1
   ▼
compute_plans row ──► dashboard history
```

The capacity path is separate and read-only:

```text
Dashboard ── GET /compute/capacity ──► probe ──► avant fabric --json ──► typed fabric DTO
```

## 6. What is real today

| Capability                              | Status                   | Evidence                                                    |
| --------------------------------------- | ------------------------ | ----------------------------------------------------------- |
| Measured CPU/RAM discovery              | Implemented              | AvanT `doctor`, `fabric`; tests                             |
| Logical CPU AI pool                     | Implemented, read-only   | `cpu-ai`; units equal measured logical cores                |
| Accelerator pool with zero capacity     | Implemented, fail-closed | `accelerator-ai`; `available: false`                        |
| Host/device memory separation           | Implemented, fail-closed | `host-ai-memory`, `device-ai-memory`                        |
| Durable planning decisions              | Implemented              | `compute_plans`; 62 control-plane tests                     |
| CPU execution                           | Implemented, opt-in      | `ZIPCLOUD_JOB_EXECUTION`, `avant run`, `avant.execution/v1` |
| Durable AI environments                 | Implemented              | `ai_environments`; `env create/show/validate/run/delete`    |
| Environment-linked training jobs        | Implemented, opt-in      | `environment_id`; executor uses environment resources       |
| Workload-aware AvanT plan               | Implemented              | `--workload`, `--framework`; `selected_backend`             |
| GPU execution                           | Not implemented          | Requests rejected                                           |
| Reservations, cancellation, distributed | Not implemented          | Fabric reports `false`; no lease API                        |
| PyTorch / CUDA compatibility            | Not claimed              | Adapter status `proposed`; no shim                          |
| Measured node telemetry                 | Not implemented          | Dashboard shows unavailable, never fabricated               |
| Multi-tenant RBAC and audit log         | Not implemented          | Single tenant scope only                                    |

## 7. AI-native specialization roadmap

### Phase A — planning and fabric (current)

- measured fabric and plan contracts;
- durable decisions and a real dashboard;
- explicit unsupported paths.

### Phase B — workload-aware admission

- versioned workload descriptors: model, batch, precision, memory shape, framework, dataset;
- artifact and model cache references;
- per-workload feasibility rules instead of a single `cpu-matmul` workload;
- quotas per tenant and per sponsored pool.

The first part of Phase B is implemented: environments persist workload/framework identity and
training parameters, and AvanT plan requests now carry that identity. Model artifacts, datasets,
per-workload rules and quotas remain open.

### Phase C — real accelerator backend

- one vendor backend (CUDA or ROCm) with a test kernel and measured device memory;
- `accelerator-ai` units defined by the backend, not by marketing;
- device-memory pool backed by real allocation;
- framework adapter with an explicit compatibility matrix.

### Phase D — execution lifecycle

- reservation lease with expiry and release;
- cancellation and timeout with a documented bound;
- checkpoint/restart for preemptible capacity;
- node agent with measured CPU/GPU/memory telemetry and provenance.

### Phase E — distributed and serverless

- multi-node placement only when transport and collectives are real;
- scale-to-zero for inference endpoints;
- model and artifact cache close to compute;
- cost ledger tied to measured usage, not estimates.

## 8. Security and abuse prevention

- AvanT is invoked without a shell; arguments are typed and bounded.
- The probe timeout is bounded by `ZIPCLOUD_AVANT_PROBE_TIMEOUT_SECONDS` (default 15 s).
- Plan requests are bounded: name ≤ 80 chars, CPU ≤ 4096, memory/VRAM ≤ 16 TiB, GPUs ≤ 64.
- Fabric and plan payloads are schema-checked; invalid contracts become `503`, not zeroes.
- A free pool needs quotas, per-tenant rate limits, abuse detection and a sponsor budget cap.
- Provider credentials stay in the control plane; they are never passed to AvanT.
- The control plane must run behind TLS and a reverse proxy before public exposure.

## 9. Acceptance gates

1. A real accelerator backend with a test kernel and measured device memory.
2. Reservation leases with expiry, release and a test that proves release after failure.
3. Cancellation and timeout across the process boundary.
4. Node telemetry with `source: measured` and no fabricated fallback.
5. At least one framework adapter with a compatibility matrix and an end-to-end example.
6. Multi-tenant RBAC, audit log, rate limits and secret management.
7. Cost ledger tied to measured allocation intervals and provider invoices.
8. A load test that proves the control plane degrades honestly when AvanT is slow or absent.

## 10. Running the slice

```bash
# Build AvanT
cmake --preset dev -S ../AvanT-framework
cmake --build --preset dev -C ../AvanT-framework

# Start ZipCloud with the probe and executor
export AVANT_BIN="$PWD/../AvanT-framework/build/dev/avant"
export ZIPCLOUD_JOB_EXECUTION=true
export ZIPCLOUD_ALLOW_DEV_LOGIN=true
export ZIPCLOUD_JWT_KEY="$(openssl rand -base64 48)"
dotnet run --project control/ZipCloud.Control.csproj
```

Open the dashboard, sign in, connect the control plane in **Settings**, then open **Compute**.

Create and run an environment from the CLI:

```bash
zipcloud env create --name train-small --cpu-cores 2 --memory-mb 512 \
  --matrix-size 128 --threads 2
zipcloud env run <environment-id> --name smoke-train
zipcloud jobs get <job-id>
```

See [cli-evolution-2026-12-05.md](cli-evolution-2026-12-05.md) for the audit and capability matrix.
