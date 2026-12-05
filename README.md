# ZipCloud

ZipCloud is a heavy cloud built to run heavy workloads without weighing down your own machine.

Independent project, separate from Luna Productions. Inspired by the Muse cloud VM, but beefed up with GPU, RAM and storage, so it can handle Unreal Engine, AI training and large builds.

## What it is

- A cloud you own, made to run heavy stuff
- Remote GPU machines you rent only when you use them
- A control panel to start, stop and watch costs from your phone
- A base for Unreal Engine projects and Luna 1 training

## Frontend vs Backend

### Frontend — what you see
- **Angular + TypeScript:** main dashboard, control panel, machines, costs, start/stop
- **React:** reusable UI components only

### Backend — what does the heavy work
- **C#:** control plane API, Windows service, .NET integration
- **Rust:** core agent, CLI `zipcloud`, scheduler, fast and safe runtime
- **C++:** native heavy modules, Unreal Engine integration, GPU / render work
- **Python:** automation, provisioning scripts, benchmarks, AI training helpers

## Stack

| Language / Tech | Role |
| --- | --- |
| **C++** | Native heavy modules, Unreal Engine integration, GPU / render work |
| **Rust** | Core agent, CLI `zipcloud`, scheduler, fast and safe runtime |
| **C#** | Control plane API, Windows service, .NET integration |
| **Python** | Automation, provisioning scripts, benchmarks, AI training helpers |
| **Angular + TypeScript** | Main dashboard, control panel |
| **React** | Reusable UI components |
| **Terraform + Docker** | Infrastructure as code, machine images |

### Notes on the frontend

Angular + TypeScript is the main dashboard. React is kept only for reusable components, to avoid maintaining two full frameworks for the same screens.

### Notes on the core

- Rust is the core, same line as MoonLn and luna-code-api.
- C++ is for Unreal and native GPU work.
- C# bridges to .NET, building on the rustsharp experience.

## Architecture

```
zipcloud/
├── core/        # Rust agent, scheduler, CLI
├── native/      # C++ modules, Unreal integration
├── control/     # C# API, Windows service
├── scripts/     # Python automation, provisioning, benchmarks
├── dashboard/   # Angular + TypeScript panel
├── ui/          # React reusable components
└── infra/       # Terraform, Docker, machine images
```

## First heavy test

1. Unreal Engine project opening and editing over remote desktop
2. Luna 1 training job on GPU
3. Large build / shader compilation

## License

MIT License. See `LICENSE`.
