# ZipCloud AI-native audit — 2026-12-05

This audit records the 0.5.0 AI-native slice: what was added, what was verified, and what remains
before ZipCloud can claim an AI-specialized cloud rather than a VM catalogue.

## 1. Scope

- AvanT 0.3.0 artificial compute fabric and plan contracts.
- ZipCloud control-plane compute probe, planner, persistence and endpoints.
- Dashboard Compute page and API integration.
- Free-access and cost policy.
- Tests, formatting, typecheck and builds.

## 2. Verified baseline

| Check                                                     | Result                                  |
| --------------------------------------------------------- | --------------------------------------- |
| AvanT `cmake --build` + `ctest`                           | 13/13 pass                              |
| AvanT `avant fabric --json`                               | Valid `avant.fabric/v1`                 |
| AvanT `avant plan --ram-mb` / `--vram-mb`                 | Exact MB requests; GPU fails closed     |
| `dotnet build control/... -warnaserror`                   | Pass, 0 warnings                        |
| `dotnet test control.tests/...`                           | 62/62 pass                              |
| `npm run typecheck`                                       | Pass                                    |
| `npm test`                                                | UI 5/5; dashboard 20/20                 |
| `npm run build`                                           | Pass; compute lazy chunk emitted        |
| `npm run format:check`                                    | Pass                                    |
| Live control-plane compute probe with a fake AvanT binary | Capacity and plan endpoints pass        |
| Missing AvanT binary                                      | `503`; no fabricated capacity           |
| Rust CLI `cargo test`                                     | 10/10 pass                              |
| Live environment create/run/delete with AvanT             | Configured, executed, reported, deleted |

## 3. Findings and disposition

| Severity | Finding                                                                  | Evidence                                     | Disposition                                                                                                                            |
| -------- | ------------------------------------------------------------------------ | -------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------- |
| P0       | The product had no AI-native resource contract; it only exposed VM SKUs. | `Catalog.cs`, `/machines`, dashboard fleet   | **Implemented** `avant.fabric/v1` consumption, durable compute plans, `/compute/*` endpoints and a Compute page.                       |
| P0       | A logical pool could be confused with extra physical capacity.           | No fabric model existed                      | **Implemented** physical provenance, zero-capacity unavailable pools and tests that cap CPU units at measured logical cores.           |
| P0       | An accelerator request could be silently mapped to CPU.                  | No request model existed                     | **Rejected explicitly.** Nonzero artificial accelerator units produce a durable rejected plan; GPU/VRAM requests fail closed in AvanT. |
| P1       | AvanT process code was duplicated and timeout semantics were local.      | `AvanTRunner` owned process launch           | **Refactored** into `AvanTProcess`; runner and probe share bounded launch, timeout, kill and output handling.                          |
| P1       | Fabric fields could be accepted without schema validation.               | No parser existed                            | **Implemented** typed parser that rejects unexpected schemas and missing fields; invalid contracts return `503`.                       |
| P1       | Planning decisions were not durable.                                     | No table existed                             | **Implemented** `compute_plans` with tenant scope, reasons, raw plan JSON and history endpoints.                                       |
| P1       | Demo mode could imply measured AI capacity.                              | Demo fleet had no compute concept            | **Fixed** Compute page shows no capacity in demo mode and states that a live AvanT-backed control plane is required.                   |
| P1       | Free access had no cost boundary.                                        | README/terms described hourly rental only    | **Documented** [free-access.md](free-access.md); planning is free, physical execution has an owner and a budget.                       |
| P2       | `avant plan` rounded MB requests to whole GB.                            | CLI parsed `--ram-gb`/`--vram-gb` only       | **Fixed** with additive `--ram-mb`/`--vram-mb`.                                                                                        |
| P2       | No reservation, cancellation or distributed execution.                   | Fabric reports `false`                       | **Open by design.** The UI states these boundaries instead of implying support.                                                        |
| P2       | No GPU backend, device memory, telemetry or framework adapter.           | `accelerator-ai` and `device-ai-memory` zero | **Open.** These are the next real engineering gates, not documentation tasks.                                                          |
| P2       | No RBAC, audit log, rate limits or multi-tenant isolation.               | Single `ZIPCLOUD_TENANT_ID`                  | **Open.** Required before a public free execution tier.                                                                                |

## 4. What changed

### AvanT 0.3.0

- `include/avant/fabric/fabric.hpp`, `src/fabric/fabric.cpp`.
- `AvanT::fabric` target, install/export and `avant fabric [--json]`.
- `avant.fabric/v1` contract with CPU/accelerator compute pools and host/device memory domains.
- Fabric tests and CTest; exact MB plan options; `docs/fabric.md`.

### ZipCloud 0.5.0

- `control/src/AvanTProcess.cs` shared process adapter.
- `control/src/AvanTComputeProbe.cs` schema-validated fabric/plan probe.
- `control/src/ComputeModels.cs` and `control/src/ComputePlanner.cs`.
- `Store` table and CRUD for `compute_plans`.
- `/compute/contracts`, `/compute/capacity`, `/compute/plans` endpoints.
- Dashboard models, API methods, Compute page, route and navigation.
- `docs/ai-native-architecture.md`, `docs/free-access.md` and this audit.
- Tests: probe parsing, missing binary, planner acceptance/rejection, API capacity/plan flow.

## 5. Verification commands

```bash
# AvanT
cmake --build ../AvanT-framework/build/dev
ctest --test-dir ../AvanT-framework/build/dev --output-on-failure
../AvanT-framework/build/dev/avant fabric --json | python3 -m json.tool

# ZipCloud
npm run format:check
npm run typecheck
npm test
npm run build
dotnet build control/ZipCloud.Control.csproj -warnaserror
dotnet test control.tests/ZipCloud.Control.Tests.csproj
```

## 6. Next acceptance gates

1. **Accelerator backend:** one real GPU backend with a test kernel, measured device memory and a
   non-zero `accelerator-ai` pool.
2. **Reservation lease:** expiry, release, oversubscription policy and a failure-release test.
3. **Cancellation and timeout:** across the AvanT process boundary, with a documented bound.
4. **Workload descriptors:** model, batch, precision, memory shape and framework, not just
   `cpu-matmul`.
5. **Telemetry:** node agent with measured CPU/GPU/memory and `source: measured`.
6. **Free-tier controls:** quotas, rate limits, sponsor budget and abuse detection.
7. **Cost ledger:** immutable usage events reconciled with provider invoices.
8. **Security:** RBAC, tenant isolation, audit log, secret manager and TLS deployment.
