# ZipCloud CLI

The `zipcloud` Rust binary is the command-line client for the ZipCloud control plane. It covers
health, providers, profiles, machines, jobs, usage, the AvanT-backed compute fabric and durable
AI compute environments.

## Install

```bash
./scripts/install-cli.sh
zipcloud --help
```

The installer wrapper is monochrome, stops before branding if `cargo install`
fails, and prints the ASCII mark only when stdout is a terminal. Direct install
is also supported:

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

## Terminal identity

The CLI renders the official cloud-and-zipper mark in plain ASCII. The cloud
outline, horizontal zipper teeth, right-hand slider (`[##]`) and diagonal pull
tab remain distinct. The standard mark is 12 lines by 46 columns; the compact
mark is 8 lines by 24 columns and is selected automatically for narrow terminals.

```text
              .--.
            .'    '.
          .'  .--.  '.
         /   /    \   \
        /   /      \   \
       /___/________\___\___________
          |=|=|=|=|=|=|=|=|=|=|    [##]
          |=|=|=|=|=|=|=|=|=|=|    [##] \
           - - - - - - - - - -     [##]  \
         .'                              \ \
        /                                 \__\
       /___________________________________\
```

The mark is printed by `zipcloud` with no command on an interactive terminal and
by `zipcloud --logo`; it is not repeated for subcommands. It is plain ASCII, has
no ANSI escapes or Unicode drawing characters, and works with `NO_COLOR=1`.
`zipcloud --json` and piped or automated invocations do not receive the mark.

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
| `zipcloud jobs list [--status <status>] [--environment <id>]`     | Queue with optional filters.                       |
| `zipcloud jobs get <id>`                                          | One job and its measured execution report.         |
| `zipcloud jobs submit --name <name> --kind <kind> --profile <id>` | Queue a job on a machine allocation.               |
| `zipcloud jobs submit ... --environment <id>`                     | Queue a job through an AI environment.             |
| `zipcloud jobs cancel <id>`                                       | Cancel a queued or running job.                    |
| `zipcloud jobs retry <id>`                                        | Requeue a finished job.                            |
| `zipcloud compute contracts`                                      | Versioned AvanT contracts and adapters.            |
| `zipcloud compute capacity`                                       | Measured compute and memory pools.                 |
| `zipcloud compute accelerators`                                   | Accelerator pools and device memory.               |
| `zipcloud compute memory`                                         | Host and device memory domains.                    |
| `zipcloud compute distributed`                                    | Distributed, reservation and lifecycle status.     |
| `zipcloud compute plans`                                          | Durable planning history.                          |
| `zipcloud compute plan ...`                                       | Request a side-effect-free plan.                   |
| `zipcloud env list`                                               | List AI environments.                              |
| `zipcloud env show <id>`                                          | One environment and its last AvanT decision.       |
| `zipcloud env create ...`                                         | Create and validate an AI environment.             |
| `zipcloud env validate <id>`                                      | Revalidate against current AvanT capacity.         |
| `zipcloud env run <id> [--name <name>]`                           | Queue a training job on the environment.           |
| `zipcloud env delete <id>`                                        | Delete an environment with no active jobs.         |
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

## AI environments

An environment is a durable, named AI configuration. Creating one sends its workload, framework,
CPU, host-memory and accelerator request through the control plane to a real AvanT plan. A
`configured` environment has a feasible AvanT decision; a `rejected` environment keeps the measured
reasons for audit. Neither status is a reservation.

```bash
zipcloud env create --name train-small \
  --workload cpu-matmul --framework native-cli \
  --cpu-cores 2 --memory-mb 512 --matrix-size 128 --threads 2

zipcloud env list
zipcloud env show <environment-id>
zipcloud env validate <environment-id>
zipcloud env run <environment-id> --name smoke-train
zipcloud jobs get <job-id>
zipcloud env delete <environment-id>
```

`env run` queues a real `training` job linked to the environment. With
`ZIPCLOUD_JOB_EXECUTION=true`, the control plane executes it through AvanT's bounded
`cpu-matmul` runtime and stores the `avant.execution/v1` report. Without the executor, the job
remains queued and `jobs get` says no report is available yet. Environment jobs have no machine
allocation and cost `$0.00` in the coordination layer; physical host cost is not metered.

Environment jobs must use `--kind training`; the control plane rejects other kinds. An environment
with queued or running jobs cannot be deleted. Completed and failed job records keep their
environment id for audit.

## Execution and monitoring

```bash
zipcloud jobs list --environment <environment-id>
zipcloud jobs get <job-id>
```

`jobs get` prints the queue state, environment or allocation target, cost, timestamps and the
measured execution fields available in `avant.execution/v1`: checksum, wall time, CPU time,
thread utilization and peak RSS. It does not fabricate a telemetry feed when no report exists.

## Capability inspection

```bash
zipcloud compute accelerators
zipcloud compute memory
zipcloud compute distributed
```

These commands read the measured `avant.fabric/v1` contract through the control plane. They show
accelerator pools with zero capacity, the separate device-memory domain, and the distributed,
reservation and cancellation flags. `compute capacity` remains the full view and also accepts the
alias `compute resources`.

## Output

Text mode is monochrome. It uses plain titles, aligned tables, separator lines and explicit empty
states; it never emits ANSI color or terminal-graphics sequences. `--no-color` and `NO_COLOR`
remain accepted for compatibility. JSON output never contains ANSI color.

## JSON and automation

Add `--json` before or after the command. JSON errors go to stderr with the same exit code:

```bash
zipcloud --json compute capacity | jq '.avantSchema, .computePools[].id'
zipcloud --json compute plan --name cpu-ai --cpu-cores 2 --memory-mb 512
zipcloud --json env list | jq '.[].status'
zipcloud --json jobs get <job-id> | jq '.resultJson'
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

| Variable           | Purpose                                           |
| ------------------ | ------------------------------------------------- |
| `ZIPCLOUD_API`     | Control-plane base URL.                           |
| `ZIPCLOUD_TOKEN`   | Bearer token.                                     |
| `ZIPCLOUD_TIMEOUT` | Request timeout in seconds; default `15`.         |
| `NO_COLOR`         | Accepted for compatibility; output is monochrome. |

Global flags: `--api`, `--token`, `--timeout`, `--json`, `--no-color`, `--logo`.

## Completion

```bash
zipcloud completions bash > /etc/bash_completion.d/zipcloud
zipcloud completions zsh > "${fpath[1]}/_zipcloud"
zipcloud completions fish > ~/.config/fish/completions/zipcloud.fish
```
