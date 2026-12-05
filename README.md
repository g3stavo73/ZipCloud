<div align="center">

<img src="docs/brand/zipcloud-logo.svg" alt="ZipCloud logo" width="112" height="112" />

# ZipCloud

**Heavy cloud for Unreal Engine, AI training and large builds.**

Rent GPU machines by the minute, watch the meter, and keep the fleet under control.

[![License](https://img.shields.io/badge/license-MIT-2ee6f6?style=flat-square&labelColor=0b3478)](LICENSE)
[![Angular](https://img.shields.io/badge/Angular-22-DD0031?style=flat-square&logo=angular&logoColor=white)](dashboard)
[![React](https://img.shields.io/badge/React-19-087EA4?style=flat-square&logo=react&logoColor=white)](ui)
[![Node](https://img.shields.io/badge/Node-%3E%3D22.12-339933?style=flat-square&logo=node.js&logoColor=white)](package.json)

[Console tour](#console-tour) · [Quick start](#quick-start) · [Widgets](#reusable-widgets) · [Architecture](#architecture)

</div>

![ZipCloud console overview](docs/screenshots/overview.png)

## What ships today

- **Fleet console** — start and stop GPU machines, watch live utilization rings, session cost and uptime.
- **Workload queue** — dispatch Unreal, training, build and render jobs, then filter, search, cancel or retry them.
- **Cost control** — daily spend chart, monthly budget meter, workload mix and CSV export.
- **Workspace settings** — control-plane URL, pinned demo mode, theme, budget and JSON snapshot export.
- **Responsive by default** — dark and light themes, down to a 390 px phone viewport.
- **Reusable widgets** — the same React sparkline and usage ring ship as framework-agnostic custom elements for Angular.

The console runs against realistic demo data out of the box. When the C# control plane is reachable, it switches
to live machine data and health checks. Jobs, usage and invoices stay in demo mode until the console is switched
to the corresponding control-plane endpoints.

## Console tour

| Fleet                                      | Workloads                                  |
| ------------------------------------------ | ------------------------------------------ |
| ![Machines](docs/screenshots/machines.png) | ![Jobs](docs/screenshots/jobs.png)         |
| **Costs**                                  | **Workspace**                              |
| ![Billing](docs/screenshots/billing.png)   | ![Settings](docs/screenshots/settings.png) |

<p align="center">
  <img src="docs/screenshots/overview-light.png" alt="ZipCloud light theme" width="82%" />
</p>

The mobile layout is a first-class target: [overview on a 390 px viewport](docs/screenshots/overview-mobile.png).

## Quick start

Requirements: **Node 22.12+** and npm.

```bash
git clone https://github.com/g3stavo73/ZipCloud.git
cd ZipCloud
npm install
npm run dev
```

Open <http://localhost:4200>. The dashboard starts in **demo mode** until a control plane is configured.

To connect the backend, open **Settings → Control plane** and use:

- `/api` with the Angular dev proxy (forwards to `http://localhost:5080`), or
- a full URL such as `http://localhost:5080`.

Then press **Save & test**. If the API is unreachable, demo data stays on.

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
- **C#** owns the control plane API, durable allocation state and the provider adapter boundary.
- **Rust** provides the `zipcloud` CLI and is the starting point for a node agent; it does not schedule or execute jobs yet.
- **C++** handles native Unreal and GPU work; the current module is a stub.
- **Python** provides provisioning and benchmark scaffolds.

More detail: [docs/architecture.md](docs/architecture.md). Brand assets and palette: [docs/brand](docs/brand).

## Status

The frontend is functional end-to-end against demo data. Machine start/stop now creates durable,
tenant-scoped allocations in SQLite and goes through a provider adapter; the only adapter is a
local development stub. Optional API-key authentication and restricted CORS are in place, but OIDC,
RBAC and network isolation are not. Jobs and usage remain durable control-plane records, while the
console still runs jobs in demo mode. Real provider provisioning, scheduling/execution, object storage
and invoice APIs remain backend work.

## License

MIT — see [LICENSE](LICENSE).
