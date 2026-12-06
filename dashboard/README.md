# ZipCloud dashboard

Angular 22 control panel for the ZipCloud AI-native artificial computing cloud. It covers the measured
compute fabric, fleet, workload queue, billing and workspace settings, and runs against demo data until
the control plane is reachable.

## Run

```bash
# from the repository root
npm install
npm run dev
```

Or serve only the dashboard (build the widgets first if `ui/dist` is missing):

```bash
npm run ui:build
npm run start -w @zipcloud/dashboard
```

The app is served at <http://localhost:4200>. `/api` is proxied to `http://localhost:5080` via
`proxy.conf.json`.

## Structure

```
src/app/
├── core/       models, demo data, formatting, theme, toasts, ZipCloudApi
├── shared/     icon, command palette, status pill, stat card, modal, toast host
├── pages/      overview, compute, machines, jobs, billing, settings
├── app.ts      shell with sidebar, top bar, palette shortcut and router outlet
└── app.routes.ts
```

## Data flow

`ZipCloudApi` is the single data boundary. It probes the control plane (`/health`), falls back to in-memory
demo data, persists the API base URL and monthly budget in `localStorage`, and advances demo machines and jobs
on a one-second tick.

## Keyboard

`Ctrl/Cmd K` opens the command palette. It searches navigation targets and workspace actions, supports
arrow-key selection, `Enter` to run and `Esc` to close. The same palette is available from the top-bar
search button.

## Scripts

| Command                                    | Description           |
| ------------------------------------------ | --------------------- |
| `npm run start -w @zipcloud/dashboard`     | Dev server on `:4200` |
| `npm run build -w @zipcloud/dashboard`     | Production build      |
| `npm run test -w @zipcloud/dashboard`      | Vitest unit tests     |
| `npm run typecheck -w @zipcloud/dashboard` | TypeScript check      |

## Widgets

The overview page uses `<zipcloud-sparkline>` and `<zipcloud-usage-ring>` from `@zipcloud/ui`. The IIFE build
is registered as a global script in `angular.json`, so the custom elements are available as soon as the app
boots.
