# @zipcloud/ui

Reusable React widgets for ZipCloud, shipped twice: as ESM for React apps and as a standalone IIFE that
registers framework-agnostic custom elements.

## Build

```bash
npm run build -w @zipcloud/ui
```

| Output                 | Entry                   | Description                                    |
| ---------------------- | ----------------------- | ---------------------------------------------- |
| `dist/zipcloud-ui.mjs` | `@zipcloud/ui`          | ESM, React externalized                        |
| `dist/zipcloud-ui.js`  | `@zipcloud/ui/elements` | IIFE, React bundled, registers custom elements |

## React

```tsx
import { Sparkline, UsageRing } from "@zipcloud/ui";
```

`Sparkline` accepts `points`, optional `labels`, `height`, `accent`, `prefix`, `suffix`, `decimals`,
`formatValue` and `ariaLabel`. `UsageRing` accepts `value` (0–100), `label`, `caption`, `size`, `stroke`,
`accent` and `trackColor`.

## Custom elements

Load the IIFE build, then use the tags directly:

```html
<script src="node_modules/@zipcloud/ui/dist/zipcloud-ui.js"></script>

<zipcloud-sparkline
  points="[8, 12, 10, 16]"
  labels='["Mon", "Tue", "Wed", "Thu"]'
></zipcloud-sparkline>
<zipcloud-usage-ring
  value="74"
  label="GPU"
  caption="RTX 4090"
></zipcloud-usage-ring>
```

Array attributes are JSON. Each widget renders into an open shadow root and reads the host page's
`--zc-accent`, `--zc-track`, `--zc-text` and `--zc-muted` custom properties, falling back to the ZipCloud
palette.

## Test

```bash
npm test -w @zipcloud/ui
```
