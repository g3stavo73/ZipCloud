# core — Rust CLI

`zipcloud` is the command-line client for the ZipCloud control plane. It manages machines and jobs,
reports provider health and usage, and reads the measured AvanT compute fabric.

```bash
cargo build --release
./target/release/zipcloud --help
./target/release/zipcloud --logo
```

The CLI is monochrome and renders the ZipCloud cloud-and-zipper mark in plain
ASCII at the interactive entry point. The mark is never added to JSON output or
piped execution. The standard form is 12 lines; narrow terminals receive an
8-line compact form.

Quick start against a local control plane:

```bash
export ZIPCLOUD_API=http://localhost:5080
./target/release/zipcloud status
./target/release/zipcloud auth dev-login --email operator@example.com --save
./target/release/zipcloud profiles
./target/release/zipcloud compute capacity
./target/release/zipcloud compute plan --name cpu-ai --cpu-cores 2 --memory-mb 512
```

Full command reference, exit codes and JSON error shape: [docs/cli.md](../docs/cli.md).

The binary is a client only. Job scheduling and node-agent execution remain in the control plane;
the CLI never invents accelerator capacity and reports rejected plans as rejected.
