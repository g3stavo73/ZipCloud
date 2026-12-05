# Contributing to ZipCloud

Thanks for helping improve ZipCloud. The console and widget package are the fastest places to contribute.

## Setup

```bash
git clone https://github.com/g3stavo73/ZipCloud.git
cd ZipCloud
npm install
npm run dev
```

The dashboard is served at <http://localhost:4200> and starts in demo mode. Build the widgets first if
`ui/dist` is missing:

```bash
npm run ui:build
```

## Before opening a pull request

```bash
npm run format:check
npm run typecheck
npm test
npm run build
```

All four must pass. Browser-facing changes should also be checked at desktop and mobile widths, in both
themes.

## Guidelines

- Keep the console dependency-light: Angular for the app, React only for reusable widgets.
- Put shared data access behind `ZipCloudApi`; do not call the control plane from page components.
- Keep demo mode working. It is the default developer experience and the fallback when the API is down.
- Match the existing visual language: mono labels, quiet borders, lime accent, no decorative noise.
- Add tests for service, formatting or shell behavior when you change it.
- Do not commit generated output (`dist/`, `.angular/`, `node_modules/`).

## Commit style

Use a short imperative subject, then a body explaining the why. Example:

```text
Add live machine stop flow

Wire POST /machines/stop through ZipCloudApi and keep the demo fallback.
```

## Pull requests

Describe the change, the screens or services affected, and how you verified it. Include screenshots for
visual changes. Link the issue when one exists.
