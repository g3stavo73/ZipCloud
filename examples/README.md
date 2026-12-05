# Runnable examples

## Development auth flow

The script exercises the same endpoints the console uses: login, JWT claims,
an authorized API call, refresh-token rotation and logout.

```bash
export ZIPCLOUD_ALLOW_DEV_LOGIN=true
export ZIPCLOUD_JWT_KEY="$(openssl rand -base64 48)"
dotnet run --project control/ZipCloud.Control.csproj

# In a second terminal:
ZIPCLOUD_API=http://localhost:5080 ./examples/auth-flow.sh
```

The refresh token stays in the cookie jar; only the short-lived JWT is printed
and sent in the `Authorization` header.

## AvanT CPU job flow

Build AvanT 0.2 or newer, then start the control plane with the executor enabled:

```bash
export ZIPCLOUD_ALLOW_DEV_LOGIN=true
export ZIPCLOUD_JWT_KEY="$(openssl rand -base64 48)"
export ZIPCLOUD_JOB_EXECUTION=true
export AVANT_BIN=/absolute/path/to/AvanT-framework/build/dev/avant
dotnet run --project control/ZipCloud.Control.csproj

# In a second terminal:
ZIPCLOUD_API=http://localhost:5080 ./examples/avant-job-flow.py
```

The script starts a local allocation, queues a training job, waits for the executor and prints
the `avant.execution/v1` checksum and wall time. Without `ZIPCLOUD_JOB_EXECUTION=true`, the job
stays queued instead of being marked failed.

## Microsoft Entra ID and Google Workspace

Register these redirect URIs on the OIDC applications:

| Provider  | Redirect URI                                    |
| --------- | ----------------------------------------------- |
| Microsoft | `http://localhost:5080/auth/callback/microsoft` |
| Google    | `http://localhost:5080/auth/callback/google`    |

Then start the control plane with the matching client credentials:

```bash
export ZIPCLOUD_MICROSOFT_CLIENT_ID=...
export ZIPCLOUD_MICROSOFT_CLIENT_SECRET=...
export ZIPCLOUD_MICROSOFT_TENANT=common
export ZIPCLOUD_GOOGLE_CLIENT_ID=...
export ZIPCLOUD_GOOGLE_CLIENT_SECRET=...
export ZIPCLOUD_WEB_URL=http://localhost:4200
export ZIPCLOUD_JWT_KEY="$(openssl rand -base64 48)"
dotnet run --project control/ZipCloud.Control.csproj
```

Open the console and choose **Continue with Microsoft** or **Continue with
Google**. The control plane validates the provider callback, maps the external
subject to a tenant-scoped user, sets the HttpOnly refresh cookie and redirects
to the console. The console then calls `/auth/refresh` to obtain a JWT.

The JWT contains `sub`, `email`, `name`, `provider`, `tenant_id`, `jti`, `iss`
and `aud`. Access tokens expire after 60 minutes by default. Refresh tokens are
random 384-bit values stored only as SHA-256 hashes and rotated on every use.

## Real compute providers

`local` is a development stub. Two real REST adapters are included:

```bash
# RunPod
export ZIPCLOUD_PROVIDERS=runpod,local
export RUNPOD_API_KEY=...
export RUNPOD_GPU_GPU_RTX4090=...
export RUNPOD_IMAGE=runpod/pytorch:2.4.0-py3.11-cuda12.4.1-devel-ubuntu22.04

# Lambda Cloud
export ZIPCLOUD_PROVIDERS=lambda,runpod,local
export LAMBDA_API_KEY=...
export LAMBDA_SSH_KEY=my-ssh-key
export LAMBDA_REGION=us-west-1
export LAMBDA_INSTANCE_GPU_RTX4090=gpu_1x_a100_sxm4
```

`ZIPCLOUD_PROVIDERS` is an ordered failover list. The health monitor checks each
provider every 30 seconds. A provider that fails two consecutive checks is
skipped for new launches, and the reconciler stops the old instance when
possible, provisions a replacement on the next healthy provider and updates the
allocation in SQLite. Set `ZIPCLOUD_AUTO_FAILOVER=false` to disable moving
existing allocations.
