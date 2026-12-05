# Changelog

All notable changes to ZipCloud are recorded here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the project uses semantic versioning.

## [Unreleased]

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
- The Rust CLI formats hourly rates correctly, URL-encodes query values and reports HTTP errors
  instead of claiming a rejected request succeeded.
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
