# control — C#

ZipCloud control plane API (.NET 8, minimal API).

Run:

```bash
dotnet run --project ZipCloud.Control.csproj
```

Endpoints:

- `GET /health`
- `GET /machines`
- `POST /machines/start?profile=gpu-rtx4090`
- `POST /machines/stop`

Status: scaffold 0.1.0. Provider calls are TODO.
