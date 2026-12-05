# core — Rust

ZipCloud core CLI. The `zipcloud` binary talks to the control plane; scheduling and node-agent execution are not implemented yet.

Build:

```bash
cargo build
cargo run -- status
cargo run -- start --profile gpu-rtx4090
```

Status: scaffold 0.1.0. The provider calls are TODO until the control plane is wired.
