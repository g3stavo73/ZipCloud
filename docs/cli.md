# ZipCloud CLI

The `zipcloud` Rust binary is the command-line client for the ZipCloud control plane. It covers
health, providers, profiles, machines, jobs, usage and the AvanT-backed compute fabric.

## Install

```bash
cargo install --path core
zipcloud --help
```

Or build a release binary without installing it:

```bash
cargo build --release --manifest-path core/Cargo.toml
./core/target/release/zipcloud --version
```

The CLI uses a native HTTP client with rustls. It does not shell out to `curl`.

## Connect and authenticate

The default control-plane URL is `http://localhost:5080`. Override it with `--api` or
`ZIPCLOUD_API`. Protected endpoints require a bearer token.

```bash
# Development login. Saves the token with 0600 permissions on Unix.
zipcloud auth dev-login --email operator@example.com --name Operator --save

# Token resolution order: --token, ZIPCLOUD_TOKEN, ~/.config/zipcloud/token.
zipcloud auth whoami
zipcloud machines list
```

`--save` writes to `$XDG_CONFIG_HOME/zipcloud/token` (or `~/.config/zipcloud/token`) and omits
the raw token from JSON output. Use
`zipcloud auth logout` to call the control plane and remove the saved token. In production, use
OIDC in the web console and pass a short-lived JWT through `ZIPCLOUD_TOKEN`; do not share token
files between users.

## Commands

| Command                                                           | Purpose                                            |
| ----------------------------------------------------------------- | -------------------------------------------------- |
| `zipcloud status`                                                 | Health, provider availability and active machines. |
| `zipcloud health`                                                 | Public `/health` response.                         |
| `zipcloud providers`                                              | Provider health and last error.                    |
| `zipcloud profiles`                                               | Machine profiles, rates and availability.          |
| `zipcloud machines list [--all]`                                  | Active machines, or the full history.              |
| `zipcloud machines get <id>`                                      | One allocation.                                    |
| `zipcloud machines start --profile <id> [--name <name>]`          | Start a machine.                                   |
| `zipcloud machines stop <id>`                                     | Stop one allocation.                               |
| `zipcloud machines stop --all`                                    | Stop the fleet explicitly.                         |
| `zipcloud jobs list [--status <status>]`                          | Queue with optional status filter.                 |
| `zipcloud jobs submit --name <name> --kind <kind> --profile <id>` | Queue a job.                                       |
| `zipcloud jobs cancel <id>`                                       | Cancel a queued or running job.                    |
| `zipcloud jobs retry <id>`                                        | Requeue a finished job.                            |
| `zipcloud compute contracts`                                      | Versioned AvanT contracts and adapters.            |
| `zipcloud compute capacity`                                       | Measured compute and memory pools.                 |
| `zipcloud compute plans`                                          | Durable planning history.                          |
| `zipcloud compute plan ...`                                       | Request a side-effect-free plan.                   |
| `zipcloud usage`                                                  | 14-day usage and cost.                             |
| `zipcloud completions <shell>`                                    | Bash, zsh or fish completion.                      |

Job kinds are `unreal`, `training`, `build` and `render`.

## Compute planning

```bash
zipcloud compute capacity
zipcloud compute plan --name cpu-ai --cpu-cores 4 --memory-mb 512
zipcloud compute plan --name gpu-check --cpu-cores 2 --memory-mb 512 \
  --gpu-count 1 --vram-mb 1024
```

A feasible plan exits `0`. A rejected plan prints its reasons and exits `6`. Rejection is a valid
answer, not a transport error. Artificial accelerator units and physical GPU/VRAM requests fail
closed while no accelerator backend is compiled in; they are never mapped to CPU. A plan is not a
reservation or a running job.

## Output

Text mode uses a cyan title, bold section headings, aligned tables with underlined headers and
status colors when stdout is a terminal. Empty collections print a clear empty state instead of
an empty table. Disable color with `--no-color` or `NO_COLOR=1`; JSON output never contains ANSI
color.

## JSON and automation

Add `--json` before or after the command. JSON errors go to stderr with the same exit code:

```bash
zipcloud --json compute capacity | jq '.avantSchema, .computePools[].id'
zipcloud --json compute plan --name cpu-ai --cpu-cores 2 --memory-mb 512
```

Error shape:

```json
{
  "schema": "zipcloud.cli.error/v1",
  "code": "auth",
  "message": "authentication required; the control plane rejected the bearer token",
  "status": 401
}
```

## Exit codes

| Code | Meaning                                  |
| ---- | ---------------------------------------- |
| `0`  | Success.                                 |
| `1`  | API, decode or runtime error.            |
| `2`  | Invalid CLI usage.                       |
| `3`  | Authentication or authorization failure. |
| `4`  | Connection or timeout failure.           |
| `5`  | Resource not found.                      |
| `6`  | Conflict, or a rejected compute plan.    |
| `7`  | Control plane or AvanT unavailable.      |

## Configuration

| Variable           | Purpose                                   |
| ------------------ | ----------------------------------------- |
| `ZIPCLOUD_API`     | Control-plane base URL.                   |
| `ZIPCLOUD_TOKEN`   | Bearer token.                             |
| `ZIPCLOUD_TIMEOUT` | Request timeout in seconds; default `15`. |
| `NO_COLOR`         | Disable ANSI color.                       |

Global flags: `--api`, `--token`, `--timeout`, `--json`, `--no-color`.

## Completion

```bash
zipcloud completions bash > /etc/bash_completion.d/zipcloud
zipcloud completions zsh > "${fpath[1]}/_zipcloud"
zipcloud completions fish > ~/.config/fish/completions/zipcloud.fish
```
