# core — Rust

ZipCloud core agent. Owns the CLI `zipcloud`, the scheduler and machine control.

Build:

```bash
cargo build
cargo run -- status
cargo run -- start --profile gpu-rtx4090
```

Status: scaffold 0.1.0. The provider calls are TODO until the control plane is wired.
