<div align="center">

<img src="docs/brand/zipcloud-logo.svg" alt="ZipCloud logo" width="112" height="112" />

# ZipCloud

**Heavy cloud for Unreal Engine, AI training and large builds.**

Rent GPU machines by the minute, watch the meter, and keep the fleet under control.

[![License](https://img.shields.io/badge/license-MIT-2ee6f6?style=flat-square&labelColor=0b3478)](LICENSE)
[![Angular](https://img.shields.io/badge/Angular-22-DD0031?style=flat-square&logo=angular&logoColor=white)](dashboard)
[![React](https://img.shields.io/badge/React-19-087EA4?style=flat-square&logo=react&logoColor=white)](ui)
[![Avalonia](https://img.shields.io/badge/Avalonia-11-8B44AC?style=flat-square)](clients)
[![.NET](https://img.shields.io/badge/.NET-8-512BD4?style=flat-square&logo=dotnet&logoColor=white)](clients)
[![Node](https://img.shields.io/badge/Node-%3E%3D22.12-339933?style=flat-square&logo=node.js&logoColor=white)](package.json)

[Console tour](#console-tour) · [Quick start](#quick-start) · [Widgets](#reusable-widgets) · [Architecture](#architecture)

</div>

![ZipCloud console overview](docs/screenshots/overview.png)

## What ships today

- **Identity-first sign-in** — Microsoft Entra ID and Google Workspace through OIDC, short-lived JWT access tokens and rotating refresh tokens in an HttpOnly cookie.
- **Fleet console** — start and stop GPU machines, watch live utilization rings, session cost and uptime.
- **Workload queue** — dispatch Unreal, training, build and render jobs, then filter, search, cancel or retry them.
- **Cost control** — daily spend chart, monthly budget meter, workload mix and CSV export.
- **Workspace settings** — control-plane URL, pinned demo mode, theme, budget and JSON snapshot export.
- **Responsive by default** — dark and light themes, down to a 390 px phone viewport.
- **Reusable widgets** — the same React sparkline and usage ring ship as framework-agnostic custom elements for Angular.

The console runs against realistic demo data out of the box. When the C# control plane is reachable, it asks for
an identity, stores the access token in session storage and switches to live machine data and provider health.
A pinned demo workspace remains available from the sign-in screen. Jobs and usage load from the control plane;
invoice endpoints remain demo-only.

## Console tour

| Sign in                                    | Fleet                                      |
| ------------------------------------------ | ------------------------------------------ |
| ![Sign in](docs/screenshots/login.png)     | ![Machines](docs/screenshots/machines.png) |
| **Workloads**                              | **Costs**                                  |
| ![Jobs](docs/screenshots/jobs.png)         | ![Billing](docs/screenshots/billing.png)   |
| **Workspace**                              |                                            |
| ![Settings](docs/screenshots/settings.png) |                                            |

<p align="center">
  <img src="docs/screenshots/overview-light.png" alt="ZipCloud light theme" width="82%" />
</p>

The mobile layout is a first-class target: [overview on a 390 px viewport](docs/screenshots/overview-mobile.png).

## Native client

`clients/` contains a shared Avalonia 11 console for desktop and Android. It talks to the same
control plane as the web console and adapts the layout down to a 390 px phone viewport.

| Desktop                                       | Android                                        |
| --------------------------------------------- | ---------------------------------------------- |
| ![Native desktop client](docs/screenshots/native-desktop.png) | ![Native Android client](docs/screenshots/native-mobile.png) |

```bash
dotnet run --project clients/ZipCloud.Desktop/ZipCloud.Desktop.csproj
dotnet build clients/ZipCloud.Mobile/ZipCloud.Mobile.csproj
```

See [clients/README.md](clients/README.md) for the Android SDK and JDK setup.

## Quick start

Requirements: **Node 22.12+** and npm.

```bash
git clone https://github.com/g3stavo73/ZipCloud.git
cd ZipCloud
npm install
npm run dev
```

Open <http://localhost:4200>. The dashboard starts on the sign-in screen. The control plane is not
running by default, so use **Open the demo workspace** or start it:

```bash
export ZIPCLOUD_ALLOW_DEV_LOGIN=true
export ZIPCLOUD_JWT_KEY="$(openssl rand -base64 48)"
dotnet run --project control/ZipCloud.Control.csproj
```

Sign in with the development identity, then connect the backend in **Settings → Control plane**:

- `/api` with the Angular dev proxy (forwards to `http://localhost:5080`), or
- a full URL such as `http://localhost:5080`.

Press **Save & test**. If the API is unreachable, demo data stays on.

### Microsoft and Google sign-in

Register two OIDC applications and point their redirect URI at the control plane:

| Provider  | Redirect URI                                    |
| --------- | ----------------------------------------------- |
| Microsoft | `http://localhost:5080/auth/callback/microsoft` |
| Google    | `http://localhost:5080/auth/callback/google`    |

Set the matching client id and secret before starting the API:

```bash
export ZIPCLOUD_MICROSOFT_CLIENT_ID=...
export ZIPCLOUD_MICROSOFT_CLIENT_SECRET=...
export ZIPCLOUD_MICROSOFT_TENANT=common
export ZIPCLOUD_GOOGLE_CLIENT_ID=...
export ZIPCLOUD_GOOGLE_CLIENT_SECRET=...
export ZIPCLOUD_WEB_URL=http://localhost:4200
export ZIPCLOUD_JWT_KEY="$(openssl rand -base64 48)"
```

The API exposes `/auth/config`, `/auth/login/{provider}`, `/auth/callback/{provider}`,
`/auth/refresh`, `/auth/logout` and `/auth/me`. Access tokens are HS256 JWTs with a one-hour
default lifetime; refresh tokens are random 384-bit values stored only as SHA-256 hashes in SQLite
and delivered as an HttpOnly, SameSite=Lax cookie. The dashboard refreshes automatically at 80% of
the token lifetime and on a full page reload.

For a runnable end-to-end example of login, JWT claims, an authorized request, refresh-token
rotation and logout, run `./examples/auth-flow.sh`. See [examples/README.md](examples/README.md)
for the OIDC and provider configuration walkthrough.

### Provider failover

`GET /providers` reports each adapter's availability, last check time, consecutive failures and
last error. A background health monitor checks every 30 seconds. A failed provisioning attempt
marks that adapter unavailable for 30 seconds, and the next request tries the next configured
adapter. After two failed health checks, the reconciler stops the old instance when possible,
provisions a replacement on the next healthy adapter and updates the allocation in SQLite. Set
`ZIPCLOUD_AUTO_FAILOVER=false` to leave existing allocations in place.

`ZIPCLOUD_PROVIDERS` is an ordered list. `local` is a development stub. Two real REST adapters are
included:

- `runpod` requires `RUNPOD_API_KEY`; per-profile GPU ids use `RUNPOD_GPU_<PROFILE_ID>`.
- `lambda` requires `LAMBDA_API_KEY` and `LAMBDA_SSH_KEY`; map each profile with
  `LAMBDA_INSTANCE_<PROFILE_ID>` and optionally set `LAMBDA_REGION`.

Provider health is visible in **Settings → Compute providers**.

### Production build

```bash
npm run build
# dashboard output: dashboard/dist/dashboard/browser
```

## Repository layout

```
zipcloud/
├── dashboard/   Angular 22 control panel (the console)
├── ui/          @zipcloud/ui — React widgets + custom elements
├── core/        Rust CLI and future node agent
├── native/      C++ modules and Unreal Engine integration
├── control/     C# control plane API and Windows service
├── clients/     Avalonia desktop and Android console
├── scripts/     Python provisioning, benchmarks and training helpers
├── infra/       Terraform, Docker and machine images
└── docs/        Architecture notes and screenshots
```

### Monorepo scripts

| Command                                                   | What it does                                             |
| --------------------------------------------------------- | -------------------------------------------------------- |
| `npm run dev`                                             | Builds the widgets, then serves the dashboard on `:4200` |
| `npm run build`                                           | Production builds for the widgets and dashboard          |
| `npm test`                                                | Runs the UI and dashboard Vitest suites                  |
| `npm run typecheck`                                       | TypeScript checks for both packages                      |
| `npm run ui:build`                                        | Builds only `@zipcloud/ui`                               |
| `npm run format`                                          | Formats the repo with Prettier                           |
| `dotnet test control.tests/ZipCloud.Control.Tests.csproj` | Runs the control-plane integration tests                 |

## Reusable widgets

`@zipcloud/ui` builds two artifacts from one React source:

| Entry                   | Format                  | Use                                      |
| ----------------------- | ----------------------- | ---------------------------------------- |
| `@zipcloud/ui`          | ESM (`zipcloud-ui.mjs`) | React 19 apps                            |
| `@zipcloud/ui/elements` | IIFE (`zipcloud-ui.js`) | Any framework; registers custom elements |

### React

```tsx
import { Sparkline, UsageRing } from "@zipcloud/ui";

<Sparkline
  points={[12, 18, 14, 22, 19, 26]}
  labels={["Mon", "Tue", "Wed", "Thu", "Fri", "Sat"]}
  prefix="$"
  decimals={2}
/>;

<UsageRing value={74} label="GPU" caption="RTX 4090" />;
```

### Custom elements

```html
<script src="node_modules/@zipcloud/ui/dist/zipcloud-ui.js"></script>

<zipcloud-sparkline
  points="[12, 18, 14, 22, 19, 26]"
  labels='["Mon", "Tue", "Wed", "Thu", "Fri", "Sat"]'
  prefix="$"
  decimals="2"
></zipcloud-sparkline>

<zipcloud-usage-ring
  value="74"
  label="GPU"
  caption="RTX 4090"
></zipcloud-usage-ring>
```

Array attributes are JSON. Widgets render inside a shadow root, inherit the console's CSS custom properties,
and fall back to the ZipCloud lime accent when used elsewhere.

The Angular dashboard loads the IIFE build through `angular.json` and uses both tags on the overview page.

## Architecture

```text
Angular dashboard
      │
      ▼
ZipCloudApi  ──HTTP──▶  C# control plane  ──▶  providers
      │                        │
      │                        ▼
      └── demo fallback     Rust agent ──▶ C++ / Unreal modules
```

- **Angular** owns routing, the shell and all console screens.
- **React** is limited to reusable visual widgets, exposed as custom elements.
- **C#** owns the control plane API, OIDC/JWT authentication, durable allocation state and the provider adapter boundary.
- **Rust** provides the `zipcloud` CLI and is the starting point for a node agent; it does not schedule or execute jobs yet.
- **C++** handles native Unreal and GPU work; the current module is a stub.
- **Python** provides provisioning and benchmark scaffolds.

More detail: [docs/architecture.md](docs/architecture.md). Brand assets and palette: [docs/brand](docs/brand).

## Status

The frontend is functional end-to-end. Microsoft and Google OIDC login, JWT access tokens, rotating
refresh tokens, provider health checks and automatic failover are implemented. Machine start/stop
creates durable, tenant-scoped allocations in SQLite and goes through a provider registry; the
shipped default is still a local development stub, while RunPod is available when configured.
RBAC, network isolation, a secret manager and audit logging remain open. Jobs and usage are
durable control-plane records and the console reads and writes them live. Real scheduling,
execution, object storage and invoice APIs remain backend work.

## License

MIT — see [LICENSE](LICENSE).
