use crate::api::{
    encode, ApiError, ApiResult, AuthResponse, Client, ComputeCapacity, ComputeContracts,
    ComputePlan, Environment, Health, Job, Machine, Profile, ProviderStatus, UsageDay, User,
};
use crate::output::{human_bytes, money, short_id, short_time, Output};
use crate::{
    AuthCommand, Cli, Commands, ComputeCommand, EnvCommand, JobCommand, JobKind, MachineCommand,
};
use serde_json::{json, Value};
use std::fs;
use std::path::PathBuf;

pub fn dispatch(cli: Cli) -> i32 {
    let output = Output::new(cli.json, cli.no_color);
    let token = resolve_token(cli.token.clone());
    let client = Client::new(&cli.api, token.as_deref(), cli.timeout);
    match run(cli, &client, &output) {
        Ok(code) => code,
        Err(error) => {
            output.error(&error);
            error.exit_code()
        }
    }
}

fn run(cli: Cli, client: &Client, output: &Output) -> ApiResult<i32> {
    match cli.command {
        Commands::Status => status(client, output),
        Commands::Health => health(client, output),
        Commands::Providers => providers(client, output),
        Commands::Profiles => profiles(client, output),
        Commands::Machines(command) => machines(client, output, command),
        Commands::Jobs(command) => jobs(client, output, command),
        Commands::Compute(command) => compute(client, output, command),
        Commands::Env(command) => env(client, output, command),
        Commands::Auth(command) => auth(client, output, command),
        Commands::Usage => usage(client, output),
        Commands::Version => version(output),
        Commands::Completions { .. } => Ok(0),
    }
}

fn status(client: &Client, output: &Output) -> ApiResult<i32> {
    let health: Health = client.get("/health")?;
    let machines = if client.has_token() {
        Some(client.get::<Vec<Machine>>("/machines")?)
    } else {
        None
    };
    if output.json {
        output.print_json(&json!({ "health": health, "machines": machines }));
        return Ok(0);
    }

    let configured = health
        .providers
        .iter()
        .filter(|item| item.configured)
        .count();
    let available = health
        .providers
        .iter()
        .filter(|item| item.configured && item.available)
        .count();
    output.title("ZipCloud control plane");
    output.kv(&[
        ("endpoint", client.base().to_string()),
        ("status", output.status(&health.status)),
        ("version", health.version.clone()),
        (
            "auth",
            if health.auth_required {
                "required".into()
            } else {
                "optional".into()
            },
        ),
        ("providers", format!("{available}/{configured} available")),
        (
            "job executor",
            output.status(if health.job_execution {
                "available"
            } else {
                "unavailable"
            }),
        ),
    ]);
    if !health.job_execution {
        output.warning(
            "queued jobs stay queued; start the control plane with ZIPCLOUD_JOB_EXECUTION=true to run them",
        );
    }

    match machines {
        Some(machines) => {
            let active = machines
                .iter()
                .filter(|machine| {
                    matches!(machine.status.as_str(), "starting" | "running" | "stopping")
                })
                .count();
            output.section(&format!(
                "Machines: {active} active / {} total",
                machines.len()
            ));
            if machines.is_empty() {
                output.line("No machines.");
            } else {
                print_machine_table(output, &machines);
            }
        }
        None => {
            output.section("Machines");
            output.line("Authentication required (pass --token or set ZIPCLOUD_TOKEN).");
        }
    }
    Ok(0)
}

fn health(client: &Client, output: &Output) -> ApiResult<i32> {
    let health: Health = client.get("/health")?;
    if output.json {
        output.print_json(&health);
        return Ok(0);
    }
    output.title(&format!("ZipCloud control plane {}", health.version));
    output.kv(&[
        ("service", health.service.clone()),
        ("status", output.status(&health.status)),
        (
            "auth",
            if health.auth_required {
                "required".into()
            } else {
                "optional".into()
            },
        ),
    ]);
    if !health.providers.is_empty() {
        output.section("Providers");
        print_provider_table(output, &health.providers);
    }
    Ok(0)
}

fn providers(client: &Client, output: &Output) -> ApiResult<i32> {
    let providers: Vec<ProviderStatus> = client.get("/providers")?;
    if output.json {
        output.print_json(&providers);
    } else {
        output.title("Provider health");
        print_provider_table(output, &providers);
    }
    Ok(0)
}

fn profiles(client: &Client, output: &Output) -> ApiResult<i32> {
    let profiles: Vec<Profile> = client.get("/profiles")?;
    if output.json {
        output.print_json(&profiles);
        return Ok(0);
    }
    output.title("Machine profiles");
    let rows = profiles
        .iter()
        .map(|profile| {
            vec![
                profile.id.clone(),
                profile.name.clone(),
                profile.gpu.clone(),
                format!("{} GB", profile.vram_gb),
                profile.cpu.clone(),
                format!("{} GB", profile.ram_gb),
                money(profile.hourly_rate),
                profile.region.clone(),
                if profile.available { "yes" } else { "no" }.to_string(),
            ]
        })
        .collect::<Vec<_>>();
    output.table(
        &[
            "ID", "NAME", "GPU", "VRAM", "CPU", "RAM", "RATE", "REGION", "READY",
        ],
        &rows,
    );
    Ok(0)
}

fn machines(client: &Client, output: &Output, command: MachineCommand) -> ApiResult<i32> {
    match command {
        MachineCommand::List { all } => {
            let path = if all {
                "/machines?all=true"
            } else {
                "/machines"
            };
            let machines: Vec<Machine> = client.get(path)?;
            if output.json {
                output.print_json(&machines);
            } else {
                output.title("Machines");
                if machines.is_empty() {
                    output.line("No machines.");
                } else {
                    print_machine_table(output, &machines);
                }
            }
            Ok(0)
        }
        MachineCommand::Get { id } => {
            let machine: Machine = client.get(&format!("/machines/{}", encode(&id)))?;
            if output.json {
                output.print_json(&machine);
            } else {
                output.title(&format!("Machine {}", machine.name));
                print_machine(output, &machine);
            }
            Ok(0)
        }
        MachineCommand::Start { profile, name } => {
            let mut path = format!("/machines/start?profile={}", encode(&profile));
            if let Some(name) = name {
                path.push_str("&name=");
                path.push_str(&encode(&name));
            }
            let machine: Machine = client.post_empty(&path)?;
            if output.json {
                output.print_json(&machine);
            } else {
                output.success(&format!(
                    "started {} ({}) on {}",
                    machine.name, machine.id, machine.provider
                ));
                output.kv(&[
                    ("status", output.status(&machine.status)),
                    ("profile", machine.profile_id.clone()),
                    ("region", machine.region.clone()),
                    ("rate", money(machine.hourly_rate)),
                ]);
            }
            Ok(0)
        }
        MachineCommand::Stop { id, all } => {
            if all && id.is_some() {
                return Err(ApiError::Usage(
                    "machines stop accepts either an id or --all, not both".to_string(),
                ));
            }
            let path = match (id, all) {
                (Some(id), false) => format!("/machines/stop?id={}", encode(&id)),
                (None, true) => "/machines/stop?all=true".to_string(),
                _ => {
                    return Err(ApiError::Usage(
                        "machines stop requires an allocation id or --all".to_string(),
                    ))
                }
            };
            let value: Value = client.post_empty(&path)?;
            if output.json {
                output.print_json(&value);
                return Ok(0);
            }
            if all {
                let stopped = value
                    .get("stopped")
                    .and_then(Value::as_array)
                    .map(Vec::len)
                    .unwrap_or(0);
                output.success(&format!("stopped {stopped} machine(s)"));
            } else {
                output.success(&format!(
                    "stopped {} ({})",
                    value.get("id").and_then(Value::as_str).unwrap_or("machine"),
                    value
                        .get("status")
                        .and_then(Value::as_str)
                        .unwrap_or("stopped")
                ));
            }
            Ok(0)
        }
    }
}

fn jobs(client: &Client, output: &Output, command: JobCommand) -> ApiResult<i32> {
    match command {
        JobCommand::List {
            status,
            environment,
        } => {
            let mut jobs: Vec<Job> = client.get("/jobs")?;
            if let Some(status) = status {
                jobs.retain(|job| job.status.eq_ignore_ascii_case(&status));
            }
            if let Some(environment) = environment {
                jobs.retain(|job| job.environment_id.as_deref() == Some(environment.as_str()));
            }
            if output.json {
                output.print_json(&jobs);
            } else {
                output.title("Jobs");
                if jobs.is_empty() {
                    output.line("No jobs.");
                } else {
                    print_job_table(output, &jobs);
                }
            }
            Ok(0)
        }
        JobCommand::Get { id } => {
            let job: Job = client.get(&format!("/jobs/{}", encode(&id)))?;
            if output.json {
                output.print_json(&job);
            } else {
                print_job(output, &job);
            }
            Ok(0)
        }
        JobCommand::Submit {
            name,
            kind,
            profile,
            allocation,
            environment,
        } => {
            if environment.is_some() && (profile.is_some() || allocation.is_some()) {
                return Err(ApiError::Usage(
                    "jobs submit accepts either --environment or --profile/--allocation"
                        .to_string(),
                ));
            }
            if environment.is_none() && profile.is_none() && allocation.is_none() {
                return Err(ApiError::Usage(
                    "jobs submit requires --environment or --profile".to_string(),
                ));
            }
            if environment.is_some() && !matches!(kind, JobKind::Training) {
                return Err(ApiError::Usage(
                    "environment jobs must use --kind training".to_string(),
                ));
            }
            let body = json!({
                "name": name,
                "kind": kind.as_str(),
                "profileId": profile,
                "allocationId": allocation,
                "environmentId": environment,
            });
            let job: Job = client.post("/jobs", &body)?;
            if output.json {
                output.print_json(&job);
            } else {
                output.success(&format!("queued {} ({})", job.name, job.id));
                let mut fields = vec![
                    ("kind", job.kind.clone()),
                    ("status", output.status(&job.status)),
                ];
                if let Some(environment) = &job.environment_id {
                    fields.push(("environment", environment.clone()));
                } else {
                    fields.push(("profile", job.profile_id.clone()));
                }
                output.kv(&fields);
            }
            Ok(0)
        }
        JobCommand::Cancel { id } => {
            let job: Job = client.post_empty(&format!("/jobs/{}/cancel", encode(&id)))?;
            if output.json {
                output.print_json(&job);
            } else {
                output.success(&format!("cancelled {} ({})", job.name, job.id));
            }
            Ok(0)
        }
        JobCommand::Retry { id } => {
            let job: Job = client.post_empty(&format!("/jobs/{}/retry", encode(&id)))?;
            if output.json {
                output.print_json(&job);
            } else {
                output.success(&format!("requeued {} ({})", job.name, job.id));
            }
            Ok(0)
        }
    }
}

fn env(client: &Client, output: &Output, command: EnvCommand) -> ApiResult<i32> {
    match command {
        EnvCommand::List => {
            let environments: Vec<Environment> = client.get("/environments")?;
            if output.json {
                output.print_json(&environments);
            } else {
                output.title("AI environments");
                if environments.is_empty() {
                    output.line("No AI environments.");
                } else {
                    print_environment_table(output, &environments);
                }
            }
            Ok(0)
        }
        EnvCommand::Show { id } => {
            let environment: Environment = client.get(&format!("/environments/{}", encode(&id)))?;
            if output.json {
                output.print_json(&environment);
            } else {
                print_environment(output, &environment);
            }
            Ok(0)
        }
        EnvCommand::Create {
            name,
            workload,
            framework,
            cpu_cores,
            memory_mb,
            accelerator_units,
            gpu_count,
            vram_mb,
            matrix_size,
            threads,
        } => {
            if cpu_cores == 0 || memory_mb <= 0 || vram_mb < 0 || matrix_size < 2 || threads == 0 {
                return Err(ApiError::Usage(
                    "cpu-cores, memory-mb, matrix-size and threads must be greater than zero; vram-mb cannot be negative"
                        .to_string(),
                ));
            }
            let body = json!({
                "name": name,
                "workload": workload,
                "framework": framework,
                "cpuCores": cpu_cores,
                "memoryMb": memory_mb,
                "acceleratorUnits": accelerator_units,
                "gpuCount": gpu_count,
                "vramMb": vram_mb,
                "matrixSize": matrix_size,
                "threads": threads,
            });
            let environment: Environment = client.post("/environments", &body)?;
            if output.json {
                output.print_json(&environment);
            } else {
                if environment.status == "configured" {
                    output.success(&format!(
                        "configured {} ({})",
                        environment.name, environment.id
                    ));
                } else {
                    output.warning(&format!(
                        "recorded {} ({}) as {}",
                        environment.name, environment.id, environment.status
                    ));
                }
                print_environment(output, &environment);
            }
            Ok(if environment.status == "configured" {
                0
            } else {
                6
            })
        }
        EnvCommand::Validate { id } => {
            let environment: Environment =
                client.post_empty(&format!("/environments/{}/validate", encode(&id)))?;
            if output.json {
                output.print_json(&environment);
            } else {
                if environment.status == "configured" {
                    output.success(&format!(
                        "validated {} ({})",
                        environment.name, environment.id
                    ));
                } else {
                    output.warning(&format!(
                        "{} ({}) is {}",
                        environment.name, environment.id, environment.status
                    ));
                }
                print_environment(output, &environment);
            }
            Ok(if environment.status == "configured" {
                0
            } else {
                6
            })
        }
        EnvCommand::Run { id, name } => {
            let body = json!({ "name": name });
            let job: Job = client.post(&format!("/environments/{}/jobs", encode(&id)), &body)?;
            if output.json {
                output.print_json(&job);
            } else {
                output.success(&format!("queued {} ({})", job.name, job.id));
                output.kv(&[
                    ("kind", job.kind.clone()),
                    (
                        "environment",
                        job.environment_id.clone().unwrap_or_else(|| id.clone()),
                    ),
                    ("status", output.status(&job.status)),
                ]);
                if !client.get::<Health>("/health")?.job_execution {
                    output.warning(
                        "the control-plane job executor is disabled; the job will remain queued",
                    );
                }
                output.line(&format!("monitor with: zipcloud jobs get {}", job.id));
            }
            Ok(0)
        }
        EnvCommand::Delete { id } => {
            let _: Value = client.delete_empty(&format!("/environments/{}", encode(&id)))?;
            if output.json {
                output.print_json(&json!({ "status": "deleted", "id": id }));
            } else {
                output.success(&format!("deleted environment {id}"));
            }
            Ok(0)
        }
    }
}

fn compute(client: &Client, output: &Output, command: ComputeCommand) -> ApiResult<i32> {
    match command {
        ComputeCommand::Contracts => {
            let contracts: ComputeContracts = client.get("/compute/contracts")?;
            if output.json {
                output.print_json(&contracts);
                return Ok(0);
            }
            output.title(&format!("Compute contracts {}", contracts.schema));
            output.kv(&[("AvanT contracts", contracts.avant_contracts.join(", "))]);
            output.section("Workloads");
            let workload_rows = contracts
                .workloads
                .iter()
                .map(|item| vec![item.id.clone(), item.status.clone(), item.detail.clone()])
                .collect::<Vec<_>>();
            output.table(&["ID", "STATUS", "DETAIL"], &workload_rows);
            output.section("Framework adapters");
            let framework_rows = contracts
                .frameworks
                .iter()
                .map(|item| vec![item.id.clone(), item.status.clone(), item.detail.clone()])
                .collect::<Vec<_>>();
            output.table(&["ID", "STATUS", "DETAIL"], &framework_rows);
            if let Some(accelerator) = contracts.artificial_accelerators {
                output.section("Artificial accelerators");
                output.kv(&[
                    ("status", output.status(&accelerator.status)),
                    ("detail", accelerator.detail),
                ]);
            }
            if let Some(environments) = contracts.environments {
                output.section("AI environments");
                output.kv(&[
                    ("status", output.status(&environments.status)),
                    ("detail", environments.detail),
                ]);
            }
            if let Some(distributed) = contracts.distributed {
                output.section("Distributed execution");
                output.kv(&[
                    ("status", output.status(&distributed.status)),
                    ("detail", distributed.detail),
                ]);
            }
            Ok(0)
        }
        ComputeCommand::Capacity => {
            let capacity: ComputeCapacity = client.get("/compute/capacity")?;
            if output.json {
                output.print_json(&capacity);
            } else {
                print_capacity(output, &capacity);
            }
            Ok(0)
        }
        ComputeCommand::Accelerators => {
            let capacity: ComputeCapacity = client.get("/compute/capacity")?;
            if output.json {
                output.print_json(&json!({
                    "schema": capacity.schema,
                    "avantSchema": capacity.avant_schema,
                    "acceleratorPools": capacity.compute_pools.iter()
                        .filter(|pool| pool.unit.eq_ignore_ascii_case("accelerator"))
                        .collect::<Vec<_>>(),
                    "deviceMemoryPools": capacity.memory_pools.iter()
                        .filter(|pool| pool.domain.eq_ignore_ascii_case("device_memory"))
                        .collect::<Vec<_>>(),
                    "frameworkAdapters": capacity.framework_adapters,
                }));
                return Ok(0);
            }
            output.title("Artificial accelerators");
            let pools = capacity
                .compute_pools
                .iter()
                .filter(|pool| pool.unit.eq_ignore_ascii_case("accelerator"))
                .collect::<Vec<_>>();
            if pools.is_empty() {
                output.line("No accelerator pools are reported by AvanT.");
            } else {
                let rows = pools
                    .iter()
                    .map(|pool| {
                        vec![
                            pool.id.clone(),
                            output.status(if pool.available {
                                "available"
                            } else {
                                "unavailable"
                            }),
                            format!("{} / {}", pool.available_units, pool.total_units),
                            if pool.backend.is_empty() {
                                "-".to_string()
                            } else {
                                pool.backend.clone()
                            },
                            pool.detail.clone(),
                        ]
                    })
                    .collect::<Vec<_>>();
                output.table(&["POOL", "STATUS", "AVAILABLE", "BACKEND", "DETAIL"], &rows);
            }
            output.section("Device memory");
            let device = capacity
                .memory_pools
                .iter()
                .filter(|pool| pool.domain.eq_ignore_ascii_case("device_memory"))
                .collect::<Vec<_>>();
            if device.is_empty() {
                output.line("No device-memory domain is reported.");
            } else {
                let rows = device
                    .iter()
                    .map(|pool| {
                        vec![
                            pool.id.clone(),
                            output.status(if pool.available {
                                "available"
                            } else {
                                "unavailable"
                            }),
                            format!(
                                "{} / {}",
                                human_bytes(pool.available_bytes),
                                human_bytes(pool.total_bytes)
                            ),
                            if pool.virtualized { "yes" } else { "no" }.to_string(),
                            pool.detail.clone(),
                        ]
                    })
                    .collect::<Vec<_>>();
                output.table(&["POOL", "STATUS", "AVAILABLE", "VIRTUAL", "DETAIL"], &rows);
            }
            output.line("");
            output.line(
                "Accelerator and VRAM requests fail closed while no backend reports measured capacity.",
            );
            Ok(0)
        }
        ComputeCommand::Memory => {
            let capacity: ComputeCapacity = client.get("/compute/capacity")?;
            if output.json {
                output.print_json(&json!({
                    "schema": capacity.schema,
                    "avantSchema": capacity.avant_schema,
                    "memoryPools": capacity.memory_pools,
                    "limitations": capacity.limitations,
                }));
                return Ok(0);
            }
            output.title("Memory domains");
            if capacity.memory_pools.is_empty() {
                output.line("No memory pools are reported by AvanT.");
            } else {
                let rows = capacity
                    .memory_pools
                    .iter()
                    .map(|pool| {
                        vec![
                            pool.id.clone(),
                            pool.domain.clone(),
                            output.status(if pool.available {
                                "available"
                            } else {
                                "unavailable"
                            }),
                            format!(
                                "{} / {}",
                                human_bytes(pool.available_bytes),
                                human_bytes(pool.total_bytes)
                            ),
                            if pool.virtualized { "yes" } else { "no" }.to_string(),
                            pool.detail.clone(),
                        ]
                    })
                    .collect::<Vec<_>>();
                output.table(
                    &["POOL", "DOMAIN", "STATUS", "AVAILABLE", "VIRTUAL", "DETAIL"],
                    &rows,
                );
            }
            output.line("");
            output.line("Host RAM is never reported as VRAM. Device memory is a separate domain.");
            Ok(0)
        }
        ComputeCommand::Distributed => {
            let capacity: ComputeCapacity = client.get("/compute/capacity")?;
            if output.json {
                output.print_json(&json!({
                    "schema": capacity.schema,
                    "avantSchema": capacity.avant_schema,
                    "distributedExecution": capacity.distributed_execution,
                    "reservations": capacity.reservations,
                    "cancellation": capacity.cancellation,
                    "telemetry": capacity.telemetry,
                    "workloads": capacity.workloads,
                    "limitations": capacity.limitations,
                }));
                return Ok(0);
            }
            output.title("Distributed execution");
            output.kv(&[
                (
                    "distributed execution",
                    output.status(if capacity.distributed_execution {
                        "available"
                    } else {
                        "unavailable"
                    }),
                ),
                (
                    "reservations",
                    output.status(if capacity.reservations {
                        "available"
                    } else {
                        "unavailable"
                    }),
                ),
                (
                    "cancellation",
                    output.status(if capacity.cancellation {
                        "available"
                    } else {
                        "unavailable"
                    }),
                ),
                ("telemetry", capacity.telemetry.clone()),
                ("workloads", capacity.workloads.join(", ")),
            ]);
            output.section("Boundaries");
            if capacity.limitations.is_empty() {
                output.line("No limitations are reported.");
            } else {
                for limitation in &capacity.limitations {
                    output.line(&format!("  - {limitation}"));
                }
            }
            Ok(0)
        }
        ComputeCommand::Plans => {
            let plans: Vec<ComputePlan> = client.get("/compute/plans")?;
            if output.json {
                output.print_json(&plans);
            } else {
                output.title("Compute plans");
                if plans.is_empty() {
                    output.line("No compute plans.");
                } else {
                    print_plan_table(output, &plans);
                }
            }
            Ok(0)
        }
        ComputeCommand::Plan {
            name,
            workload,
            framework,
            cpu_cores,
            memory_mb,
            accelerator_units,
            gpu_count,
            vram_mb,
        } => {
            if cpu_cores == 0 || memory_mb <= 0 || vram_mb < 0 {
                return Err(ApiError::Usage(
                    "cpu-cores and memory-mb must be greater than zero; vram-mb cannot be negative"
                        .to_string(),
                ));
            }
            let body = json!({
                "name": name,
                "workload": workload,
                "framework": framework,
                "cpuCores": cpu_cores,
                "memoryMb": memory_mb,
                "acceleratorUnits": accelerator_units,
                "gpuCount": gpu_count,
                "vramMb": vram_mb,
            });
            let plan: ComputePlan = client.post("/compute/plans", &body)?;
            if output.json {
                output.print_json(&plan);
            } else {
                print_plan(output, &plan);
            }
            Ok(if plan.status == "feasible" { 0 } else { 6 })
        }
    }
}

fn auth(client: &Client, output: &Output, command: AuthCommand) -> ApiResult<i32> {
    match command {
        AuthCommand::DevLogin { email, name, save } => {
            let body = json!({
                "email": email,
                "name": name.unwrap_or_else(|| email.split('@').next().unwrap_or("operator").to_string()),
            });
            let response: AuthResponse = client.post("/auth/dev-login", &body)?;
            if save {
                let path = save_token(&response.access_token)?;
                if !output.json {
                    output.success(&format!(
                        "signed in as {} <{}>",
                        response.user.name, response.user.email
                    ));
                    output.line(&format!("token saved to {}", path.display()));
                }
            } else if !output.json {
                output.success(&format!(
                    "signed in as {} <{}>",
                    response.user.name, response.user.email
                ));
                output.line(&format!("token: {}", response.access_token));
            }
            if output.json {
                if save {
                    output.print_json(&json!({
                        "user": response.user,
                        "expiresIn": response.expires_in,
                        "tokenSaved": true,
                    }));
                } else {
                    output.print_json(&response);
                }
            }
            Ok(0)
        }
        AuthCommand::Whoami => {
            let user: User = client.get("/auth/me")?;
            if output.json {
                output.print_json(&user);
            } else {
                output.kv(&[
                    ("id", user.id.clone()),
                    ("name", user.name.clone()),
                    ("email", user.email.clone()),
                    ("provider", user.provider.clone()),
                    ("tenant", user.tenant_id.clone()),
                ]);
            }
            Ok(0)
        }
        AuthCommand::Logout => {
            let _: Value = client.post_empty("/auth/logout").unwrap_or(Value::Null);
            let removed = remove_token();
            if output.json {
                output.print_json(&json!({ "status": "signed_out", "token_removed": removed }));
            } else {
                output.success(if removed {
                    "signed out; saved token removed"
                } else {
                    "signed out"
                });
            }
            Ok(0)
        }
    }
}

fn usage(client: &Client, output: &Output) -> ApiResult<i32> {
    let usage: Vec<UsageDay> = client.get("/usage")?;
    if output.json {
        output.print_json(&usage);
        return Ok(0);
    }
    if usage.is_empty() {
        output.line("No usage in the last 14 days.");
        return Ok(0);
    }
    let rows = usage
        .iter()
        .map(|day| {
            vec![
                day.date.clone(),
                day.label.clone(),
                format!("{:.1}", day.hours),
                money(day.cost),
                day.jobs.to_string(),
            ]
        })
        .collect::<Vec<_>>();
    output.table(&["DATE", "LABEL", "HOURS", "COST", "JOBS"], &rows);
    let hours: f64 = usage.iter().map(|day| day.hours).sum();
    let cost: f64 = usage.iter().map(|day| day.cost).sum();
    output.section("14-day total");
    output.line(&format!("{hours:.1} hours · {}", money(cost)));
    Ok(0)
}

fn version(output: &Output) -> ApiResult<i32> {
    let version = env!("CARGO_PKG_VERSION");
    if output.json {
        output.print_json(&json!({ "name": "zipcloud", "version": version }));
    } else {
        output.line(&format!("zipcloud {version}"));
    }
    Ok(0)
}

fn print_provider_table(output: &Output, providers: &[ProviderStatus]) {
    let rows = providers
        .iter()
        .map(|provider| {
            vec![
                provider.name.clone(),
                yes_no(provider.configured),
                output.status(if provider.available {
                    "available"
                } else {
                    "unavailable"
                }),
                provider.consecutive_failures.to_string(),
                provider
                    .last_error
                    .clone()
                    .unwrap_or_else(|| "-".to_string()),
            ]
        })
        .collect::<Vec<_>>();
    output.table(
        &["NAME", "CONFIGURED", "AVAILABLE", "FAILURES", "LAST ERROR"],
        &rows,
    );
}

fn print_machine_table(output: &Output, machines: &[Machine]) {
    let rows = machines
        .iter()
        .map(|machine| {
            vec![
                short_id(&machine.id),
                machine.name.clone(),
                machine.profile_id.clone(),
                output.status(&machine.status),
                machine.provider.clone(),
                machine.region.clone(),
                money(machine.hourly_rate),
                short_time(machine.started_at.as_deref().unwrap_or("")),
            ]
        })
        .collect::<Vec<_>>();
    output.table(
        &[
            "ID", "NAME", "PROFILE", "STATUS", "PROVIDER", "REGION", "RATE", "STARTED",
        ],
        &rows,
    );
}

fn print_machine(output: &Output, machine: &Machine) {
    output.kv(&[
        ("id", machine.id.clone()),
        ("name", machine.name.clone()),
        ("profile", machine.profile_id.clone()),
        ("status", output.status(&machine.status)),
        ("provider", machine.provider.clone()),
        (
            "instance",
            machine
                .provider_instance_id
                .clone()
                .unwrap_or_else(|| "-".to_string()),
        ),
        ("region", machine.region.clone()),
        (
            "gpu",
            if machine.gpu.is_empty() {
                "-".to_string()
            } else {
                format!("{} ({} GB)", machine.gpu, machine.vram_gb)
            },
        ),
        ("cpu", machine.cpu.clone()),
        ("ram", format!("{} GB", machine.ram_gb)),
        ("storage", format!("{} GB", machine.storage_gb)),
        ("rate", money(machine.hourly_rate)),
        ("created", short_time(&machine.created_at)),
        (
            "started",
            short_time(machine.started_at.as_deref().unwrap_or("")),
        ),
        (
            "stopped",
            short_time(machine.stopped_at.as_deref().unwrap_or("")),
        ),
        (
            "last error",
            machine
                .last_error
                .clone()
                .unwrap_or_else(|| "-".to_string()),
        ),
    ]);
}

fn print_job_table(output: &Output, jobs: &[Job]) {
    let rows = jobs
        .iter()
        .map(|job| {
            let target = match &job.environment_id {
                Some(environment) => format!("env:{}", short_id(environment)),
                None => job.profile_id.clone(),
            };
            vec![
                short_id(&job.id),
                job.name.clone(),
                job.kind.clone(),
                output.status(&job.status),
                format!("{:.0}%", job.progress),
                money(job.cost),
                target,
                short_time(&job.queued_at),
            ]
        })
        .collect::<Vec<_>>();
    output.table(
        &[
            "ID", "NAME", "KIND", "STATUS", "PROGRESS", "COST", "TARGET", "QUEUED",
        ],
        &rows,
    );
}

fn print_job(output: &Output, job: &Job) {
    output.title(&format!("Job {}", job.name));
    output.kv(&[
        ("id", job.id.clone()),
        ("kind", job.kind.clone()),
        ("status", output.status(&job.status)),
        ("progress", format!("{:.0}%", job.progress)),
        (
            "environment",
            job.environment_id
                .clone()
                .unwrap_or_else(|| "-".to_string()),
        ),
        (
            "profile",
            if job.profile_id.is_empty() {
                "-".to_string()
            } else {
                job.profile_id.clone()
            },
        ),
        (
            "allocation",
            job.allocation_id.clone().unwrap_or_else(|| "-".to_string()),
        ),
        ("cost", money(job.cost)),
        ("queued", short_time(&job.queued_at)),
        (
            "started",
            short_time(job.started_at.as_deref().unwrap_or("")),
        ),
        (
            "finished",
            short_time(job.finished_at.as_deref().unwrap_or("")),
        ),
        (
            "last error",
            job.last_error.clone().unwrap_or_else(|| "-".to_string()),
        ),
    ]);

    match job.result_json.as_deref() {
        Some(report) if !report.trim().is_empty() => {
            output.section("Measured execution report");
            match serde_json::from_str::<Value>(report) {
                Ok(value) => {
                    let mut fields = Vec::new();
                    for (key, label) in [
                        ("schema", "schema"),
                        ("workload", "workload"),
                        ("succeeded", "succeeded"),
                        ("checksum", "checksum"),
                        ("wall_time_us", "wall time (us)"),
                        ("cpu_time_us", "cpu time (us)"),
                        ("thread_utilization_percent", "thread utilization (%)"),
                    ] {
                        if let Some(value) = value.get(key) {
                            let text = value
                                .as_str()
                                .map(str::to_string)
                                .unwrap_or_else(|| value.to_string());
                            fields.push((label, text));
                        }
                    }
                    if let Some(peak) = value.get("peak_rss_bytes").and_then(Value::as_i64) {
                        fields.push(("peak RSS", human_bytes(peak)));
                    }
                    output.kv(&fields);
                }
                Err(_) => output.line(report),
            }
        }
        _ if matches!(job.status.as_str(), "queued" | "running") => {
            output.section("Measured execution report");
            output.line("No execution report yet.");
        }
        _ => {}
    }
}

fn print_environment_table(output: &Output, environments: &[Environment]) {
    let rows = environments
        .iter()
        .map(|environment| {
            vec![
                short_id(&environment.id),
                environment.name.clone(),
                environment.workload.clone(),
                output.status(&environment.status),
                environment.cpu_cores.to_string(),
                format!("{} MiB", environment.memory_mb),
                environment.matrix_size.to_string(),
                environment.threads.to_string(),
                short_time(&environment.updated_at),
            ]
        })
        .collect::<Vec<_>>();
    output.table(
        &[
            "ID", "NAME", "WORKLOAD", "STATUS", "CORES", "MEMORY", "MATRIX", "THREADS", "UPDATED",
        ],
        &rows,
    );
}

fn print_environment(output: &Output, environment: &Environment) {
    output.kv(&[
        ("id", environment.id.clone()),
        ("name", environment.name.clone()),
        ("status", output.status(&environment.status)),
        ("workload", environment.workload.clone()),
        ("framework", environment.framework.clone()),
        ("cpu cores", environment.cpu_cores.to_string()),
        ("memory", format!("{} MiB", environment.memory_mb)),
        (
            "accelerators",
            format!(
                "{} artificial / {} GPU",
                environment.accelerator_units, environment.gpu_count
            ),
        ),
        ("vram", format!("{} MiB", environment.vram_mb)),
        ("matrix size", environment.matrix_size.to_string()),
        ("threads", environment.threads.to_string()),
        ("plan", environment.plan_id.clone()),
        ("created", short_time(&environment.created_at)),
        ("updated", short_time(&environment.updated_at)),
        (
            "validated",
            short_time(environment.validated_at.as_deref().unwrap_or("")),
        ),
    ]);
    if !environment.reasons.is_empty() {
        output.section("Last AvanT decision");
        for reason in &environment.reasons {
            output.line(&format!("  - {reason}"));
        }
    }
    output.section("Lifecycle");
    if environment.status == "configured" {
        output.line("  Configured and validated. This is not a reservation.");
        output.line(&format!(
            "  Run a training job with: zipcloud env run {}",
            environment.id
        ));
    } else {
        output.line("  Rejected. Adjust the request and validate again.");
    }
}

fn print_capacity(output: &Output, capacity: &ComputeCapacity) {
    output.title(&format!("AvanT fabric {}", capacity.avant_schema));
    output.kv(&[
        ("schema", capacity.schema.clone()),
        ("source", capacity.source.clone()),
        ("generated", short_time(&capacity.generated_at)),
        ("logical cores", capacity.logical_cores.to_string()),
        (
            "host memory",
            format!(
                "{} available / {} total",
                human_bytes(capacity.host_memory_available_bytes),
                human_bytes(capacity.host_memory_total_bytes)
            ),
        ),
        ("telemetry", capacity.telemetry.clone()),
        (
            "capabilities",
            format!(
                "distributed={}, reservations={}, cancellation={}",
                capacity.distributed_execution, capacity.reservations, capacity.cancellation
            ),
        ),
    ]);
    output.section("Compute pools");
    let compute_rows = capacity
        .compute_pools
        .iter()
        .map(|pool| {
            vec![
                pool.id.clone(),
                pool.kind.clone(),
                pool.unit.clone(),
                output.status(if pool.available {
                    "available"
                } else {
                    "unavailable"
                }),
                format!("{} / {}", pool.available_units, pool.total_units),
                if pool.backend.is_empty() {
                    "-".to_string()
                } else {
                    pool.backend.clone()
                },
            ]
        })
        .collect::<Vec<_>>();
    output.table(
        &["POOL", "KIND", "UNIT", "STATUS", "AVAILABLE", "BACKEND"],
        &compute_rows,
    );
    output.section("Memory pools");
    let memory_rows = capacity
        .memory_pools
        .iter()
        .map(|pool| {
            vec![
                pool.id.clone(),
                pool.domain.clone(),
                output.status(if pool.available {
                    "available"
                } else {
                    "unavailable"
                }),
                format!(
                    "{} / {}",
                    human_bytes(pool.available_bytes),
                    human_bytes(pool.total_bytes)
                ),
                if pool.virtualized { "yes" } else { "no" }.to_string(),
            ]
        })
        .collect::<Vec<_>>();
    output.table(
        &["POOL", "DOMAIN", "STATUS", "AVAILABLE", "VIRTUAL"],
        &memory_rows,
    );
    output.section("Framework adapters");
    let adapter_rows = capacity
        .framework_adapters
        .iter()
        .map(|adapter| {
            vec![
                adapter.id.clone(),
                adapter.status.clone(),
                adapter.detail.clone(),
            ]
        })
        .collect::<Vec<_>>();
    output.table(&["ADAPTER", "STATUS", "DETAIL"], &adapter_rows);
    if !capacity.limitations.is_empty() {
        output.section("Boundaries");
        for limitation in &capacity.limitations {
            output.line(&format!("  - {limitation}"));
        }
    }
}

fn print_plan_table(output: &Output, plans: &[ComputePlan]) {
    let rows = plans
        .iter()
        .map(|plan| {
            vec![
                short_id(&plan.id),
                plan.name.clone(),
                plan.workload.clone(),
                output.status(&plan.status),
                plan.cpu_cores.to_string(),
                format!("{} MiB", plan.memory_mb),
                format!("{}/{}", plan.accelerator_units, plan.gpu_count),
                short_time(&plan.created_at),
            ]
        })
        .collect::<Vec<_>>();
    output.table(
        &[
            "ID", "NAME", "WORKLOAD", "STATUS", "CORES", "MEMORY", "ACC/GPU", "CREATED",
        ],
        &rows,
    );
}

fn print_plan(output: &Output, plan: &ComputePlan) {
    output.line(&format!(
        "plan {}: {}",
        plan.name,
        output.status(&plan.status)
    ));
    output.kv(&[
        ("id", plan.id.clone()),
        ("workload", plan.workload.clone()),
        ("framework", plan.framework.clone()),
        ("cpu cores", plan.cpu_cores.to_string()),
        ("memory", format!("{} MiB", plan.memory_mb)),
        (
            "accelerators",
            format!(
                "{} artificial / {} GPU",
                plan.accelerator_units, plan.gpu_count
            ),
        ),
        ("vram", format!("{} MiB", plan.vram_mb)),
        ("created", short_time(&plan.created_at)),
    ]);
    if !plan.reasons.is_empty() {
        output.section("Reasons");
        for reason in &plan.reasons {
            output.line(&format!("  - {reason}"));
        }
    }
}

fn yes_no(value: bool) -> String {
    if value { "yes" } else { "no" }.to_string()
}

fn resolve_token(explicit: Option<String>) -> Option<String> {
    explicit
        .filter(|token| !token.trim().is_empty())
        .or_else(read_token)
}

fn config_dir() -> Option<PathBuf> {
    if let Some(path) = std::env::var_os("XDG_CONFIG_HOME") {
        return Some(PathBuf::from(path));
    }
    if let Some(home) = std::env::var_os("HOME") {
        return Some(PathBuf::from(home).join(".config"));
    }
    std::env::var_os("APPDATA").map(PathBuf::from)
}

fn token_path() -> Option<PathBuf> {
    config_dir().map(|directory| directory.join("zipcloud").join("token"))
}

fn read_token() -> Option<String> {
    let path = token_path()?;
    fs::read_to_string(path)
        .ok()
        .map(|token| token.trim().to_string())
        .filter(|token| !token.is_empty())
}

fn save_token(token: &str) -> ApiResult<PathBuf> {
    let path = token_path().ok_or_else(|| {
        ApiError::Usage("could not determine a config directory for --save".to_string())
    })?;
    if let Some(parent) = path.parent() {
        fs::create_dir_all(parent).map_err(|error| ApiError::Local(error.to_string()))?;
    }
    fs::write(&path, format!("{token}\n")).map_err(|error| ApiError::Local(error.to_string()))?;
    #[cfg(unix)]
    {
        use std::os::unix::fs::PermissionsExt;
        let permissions = fs::Permissions::from_mode(0o600);
        fs::set_permissions(&path, permissions)
            .map_err(|error| ApiError::Local(error.to_string()))?;
    }
    Ok(path)
}

fn remove_token() -> bool {
    token_path()
        .and_then(|path| fs::remove_file(path).ok())
        .is_some()
}

#[cfg(test)]
mod tests {
    use super::{config_dir, token_path};

    #[test]
    fn config_path_is_under_a_config_directory() {
        let directory = config_dir().expect("config directory");
        let path = token_path().expect("token path");
        assert!(path.starts_with(directory));
        assert!(path.ends_with("zipcloud/token"));
    }
}
