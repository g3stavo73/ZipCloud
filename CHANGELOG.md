# Changelog

All notable changes to ZipCloud are recorded here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the project uses semantic versioning.

## [Unreleased]

### Added

- Durable tenant-scoped AI environments (`ai_environments`) with AvanT plan validation and
  `configured`/`rejected` lifecycle states.
- `GET/POST /environments`, `POST /environments/{id}/validate`, `POST /environments/{id}/jobs` and
  `DELETE /environments/{id}` control-plane endpoints.
- `zipcloud env list|show|create|validate|run|delete` commands.
- `zipcloud jobs get` and `jobs list --environment`, including measured execution report rendering.
- `zipcloud compute accelerators`, `compute memory` and `compute distributed` capability views.
- Environment-linked training jobs executed through AvanT with the environment's CPU, memory,
  matrix and thread settings.
- `GET /jobs/{id}` and an optional `environment_id` on job records.
- AvanT plan requests now carry `--workload` and `--framework`; AvanT rejects unsupported values
  and reports `selected_backend`.
- `docs/cli-evolution-2026-12-05.md` with the audit, capability matrix and next gates.
- Monochrome ASCII cloud-and-zipper mark at the interactive entry point, after a successful
  `scripts/install-cli.sh` install, and through `zipcloud --logo`. JSON and piped output never
  receive the mark.
- Keyboard-first command palette (`Ctrl/Cmd K`) covering navigation, theme switching, live data
  reconnects and sign-out, with filtering, arrow-key selection and an empty state.

### Changed

- `jobs submit` accepts `--environment` as an alternative to `--profile` while preserving the
  existing profile/allocation path.
- `compute capacity` accepts the `compute resources` alias.
- Control-plane health reports whether the opt-in job executor is enabled.
- Environment jobs cost `$0.00` in the coordination layer; physical host cost is not metered.
- `zipcloud` text output is monochrome: plain titles, aligned tables, separator lines and explicit
  empty states. `--no-color` and `NO_COLOR` remain accepted for compatibility.
- `zipcloud` restores the default `SIGPIPE` behavior so commands piped into `head` exit cleanly
  instead of panicking.

## [0.5.0] - 2026-12-05

### Added

- AI-native Compute page backed by AvanT's measured `avant.fabric/v1` contract.
- `/compute/contracts`, `/compute/capacity`, `/compute/plans` and `/compute/plans/{id}` control-plane endpoints.
- Durable tenant-scoped `compute_plans` records with feasible/rejected decisions, reasons and raw plan JSON.
- `AvanTComputeProbe` with schema validation and bounded process timeout.
- `AvanTProcess` shared process adapter used by both the compute probe and the job executor.
- Exact `--ram-mb`/`--vram-mb` planning requests from ZipCloud.
- Explicit rejection of artificial accelerator units when no accelerator backend exists.
- AI-native architecture, free-access and audit documentation.
- Professional `zipcloud` Rust CLI: native rustls HTTP client, dev-login token storage with `0600` permissions, health/providers/profiles, machine and job commands, compute capacity/contracts/plans, usage, JSON output, documented exit codes and shell completion.

### Changed

- AvanT integration baseline is now 0.3.0 (`avant.fabric/v1`, `avant.plan/v1`, `avant.execution/v1`).
- Control plane version is 0.5.0; dashboard shows the new Compute navigation entry.
- Compute capacity is never fabricated in demo mode; a live AvanT-backed control plane is required.

### Fixed

- Planning requests no longer round memory to whole gigabytes.
- A missing or invalid AvanT binary returns `503` instead of inventing zero capacity.

## [0.4.0] - 2026-12-05

### Added

- Microsoft and Google OIDC login with PKCE, tenant-scoped user records and a development login for local use.
- JWT access tokens, rotating refresh tokens stored as SHA-256 hashes, and a smart bearer/API-key authentication scheme.
- Sign-in screen, auth callback screen, route guard, bearer interceptor, session refresh and sign-out in the dashboard.
- Provider health monitor with per-adapter status, 30-second cooldown and automatic failover to the next configured provider.
- Automatic reconciliation of running allocations: missing, terminated or preempted instances move to the next healthy provider, with the old instance stopped when possible.
- RunPod and Lambda Cloud REST adapters alongside the local development adapter, selected with `ZIPCLOUD_PROVIDERS`.
- Runnable auth example (`examples/auth-flow.sh`) covering login, JWT claims, an authorized call, refresh rotation and logout.
- Provider health card in Settings and provider status in `GET /health`.
- Live jobs and usage in the dashboard, including dispatch, cancel and retry against the control plane.
- Durable SQLite-backed allocations and jobs in the control plane; state now survives restarts.
- Tenant-scoped allocation ids separate from profile SKUs, so one profile can have multiple machines.
- Provider adapter boundary with a clearly labelled local-development stub.
- Optional `X-API-Key` authentication, tenant scoping and restricted CORS configuration.
- Control-plane integration tests covering multiple allocations, stop semantics, job cancellation, API-key auth, JWT auth and refresh rotation.
- Provider registry tests covering failover, unconfigured adapters, health failure and stop routing.
- Dashboard support for allocation-based machine data, multiple machines per profile and provider health.
- Shared Avalonia console with desktop and Android heads, typed API client and responsive 390 px layout.

### Changed

- All control-plane API endpoints except health and auth now require a bearer JWT or `X-API-Key`.
- `POST /machines/stop` now requires an allocation id or an explicit `?all=true`; it no longer stops the fleet implicitly.
- The dashboard reloads the live fleet after a stop instead of leaving a stale local row.

### Fixed

- Live-mode machine starts now refresh the control plane fleet instead of adding a duplicate
  local machine, and reconnects preserve each machine's original start time.
- Job IDs stay unique when several jobs are created in the same millisecond.
- The control plane returns a clear 400 for job requests without a profile instead of failing on
  a null lookup.
- The Rust CLI now uses typed API responses, sends bearer tokens, surfaces JSON error bodies and
  never prints a rejected plan as success.
- Turning demo mode back on restores the demo fleet rather than keeping stale live data.

## [0.1.0] - 2026-12-05

### Added

- Angular 22 console with overview, machines, jobs, billing and settings screens.
- Fleet start/stop, live demo ticker, utilization rings, spend chart and budget meter.
- Job queue with search, status filters, dispatch modal, cancel and retry.
- Demo data fallback plus live `GET /health`, `GET /machines`, `POST /machines/start` and
  `POST /machines/stop` integration.
- `@zipcloud/ui` React widgets: ESM build, standalone IIFE custom elements and TypeScript declarations.
- Responsive dark and light themes, toast notifications, CSV and JSON exports.
- Cyan cloud/zipper logo, favicon and matching navy/cyan brand palette.
- Root README with screenshots, package READMEs, architecture notes, CI and repository metadata.
