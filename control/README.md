# control — C#

ZipCloud control plane API (.NET 8, minimal API).

Run:

```bash
dotnet run --project ZipCloud.Control.csproj
# listens on http://localhost:5080 by default (see Properties/launchSettings.json
# or set ASPNETCORE_URLS=http://localhost:5080)
```

The Angular dashboard proxies `/api` to `http://localhost:5080`
(`dashboard/proxy.conf.json`), so `GET /api/health` reaches `GET /health`.

## Contract with the dashboard

Machine ids **are** profile ids. The dashboard maps a machine to its
profile by `machine.id` (`fromControl` in `zipcloud-api.service.ts`), so
`GET /machines` must return one machine per profile:

| id            | gpu      | ramGb |
| ------------- | -------- | ----- |
| `gpu-rtx4090` | RTX 4090 | 64    |
| `gpu-rtx3090` | RTX 3090 | 48    |
| `gpu-a100-80` | A100 SXM | 128   |
| `cpu-build`   | No GPU   | 128   |

## Endpoints

- `GET /health` → `{ service, status, version }`
- `GET /profiles`
- `GET /machines` → `ControlMachine[] { id, gpu, ramGb, status }`
- `GET /machines/{id}`
- `POST /machines/start?profile=gpu-rtx4090` → 409 if already running
- `POST /machines/stop?id=gpu-rtx4090` (also accepts `?profile=` / `?machineId=`;
  with no id it stops every running machine)
- `POST /machines/{id}/stop`
- `GET /jobs`
- `POST /jobs` with `{ name, kind, profileId }`, kind is
  `unreal | training | build | render`
- `POST /jobs/{id}/cancel`
- `POST /jobs/{id}/retry`
- `GET /usage` → last 14 days of `{ date, label, hours, cost, jobs }`

CORS is open (`AllowAnyOrigin`) so the dashboard can also call the API
directly at `http://localhost:5080` instead of through the `/api` proxy.

## Status

0.2.0. State is in-memory and resets on restart. Provider calls
(RunPod / Vast.ai) are still TODO — `start`/`stop` only flip the
in-memory status for now. Jobs and usage are real endpoints backed by
that in-memory state; the dashboard still keeps jobs in local demo
mode until it is switched to call them.
