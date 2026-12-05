# ZipCloud architecture (draft)

## Flow

1. User opens the dashboard (Angular + TypeScript).
2. Dashboard calls the control plane (C# API).
3. Control plane rents a GPU machine from the provider.
4. Core agent (Rust CLI) runs on the machine and dispatches the job.
5. Native modules (C++) do the Unreal / GPU work.
6. Python scripts provision, benchmark and help train models.
7. Machine is released when the job ends, to stop the hourly cost.

## Profiles (planned)

- `gpu-rtx4090`: RTX 4090 24 GB, 64 GB RAM, 1 TB NVMe, Ubuntu 24.04
- `gpu-rtx3090`: cheaper, for smaller jobs
- `cpu-build`: no GPU, for large builds only
