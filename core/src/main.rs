mod api;
mod commands;
mod logo;
mod output;

use clap::{CommandFactory, Parser, Subcommand, ValueEnum};
use clap_complete::{generate, Shell};

const DEFAULT_API: &str = "http://localhost:5080";

#[derive(Parser)]
#[command(
    name = "zipcloud",
    version,
    color = clap::ColorChoice::Never,
    about = "ZipCloud AI compute cloud CLI",
    long_about = "A professional command-line client for the ZipCloud control plane.\n\n\
                  The CLI reads measured AvanT fabric capacity, plans logical AI compute,\n\
                  and manages machines and jobs. It never invents accelerator capacity:\n\
                  rejected plans are reported as rejected.",
    after_help = "Examples:\n  zipcloud status\n  zipcloud profiles\n  zipcloud machines start --profile gpu-rtx4090\n  zipcloud jobs submit --name train --kind training --profile gpu-rtx4090\n  zipcloud env create --name train-small --cpu-cores 2 --memory-mb 512\n  zipcloud env run <environment-id> --name smoke-train\n  zipcloud jobs get <job-id>\n  zipcloud compute capacity\n  zipcloud compute plan --name cpu-ai --cpu-cores 4 --memory-mb 512\n  zipcloud --json compute capacity\n  zipcloud --logo\n\nEnvironment:\n  ZIPCLOUD_API      Control-plane base URL (default http://localhost:5080)\n  ZIPCLOUD_TOKEN    Bearer token for protected endpoints\n  NO_COLOR          Accepted for compatibility; output is monochrome\n\nExit codes:\n  0 success, 1 API/runtime error, 2 usage, 3 auth, 4 connection/timeout,\n  5 not found, 6 conflict or rejected plan, 7 unavailable."
)]
pub struct Cli {
    /// Control-plane base URL.
    #[arg(
        long,
        global = true,
        env = "ZIPCLOUD_API",
        default_value = DEFAULT_API,
        value_name = "URL"
    )]
    pub api: String,

    /// Bearer token for protected endpoints.
    #[arg(long, global = true, env = "ZIPCLOUD_TOKEN", value_name = "TOKEN")]
    pub token: Option<String>,

    /// Request timeout in seconds.
    #[arg(
        long,
        global = true,
        env = "ZIPCLOUD_TIMEOUT",
        default_value_t = 15,
        value_name = "SECONDS"
    )]
    pub timeout: u64,

    /// Emit machine-readable JSON.
    #[arg(long, global = true)]
    pub json: bool,

    /// Accepted for compatibility; output is monochrome.
    #[arg(long, global = true)]
    pub no_color: bool,

    #[command(subcommand)]
    pub command: Commands,
}

#[derive(Subcommand)]
pub enum Commands {
    /// Show control-plane health, providers and active machines.
    Status,
    /// Show the public health endpoint.
    Health,
    /// List provider health.
    Providers,
    /// List machine profiles.
    Profiles,
    /// Manage machines.
    #[command(subcommand)]
    Machines(MachineCommand),
    /// Manage jobs.
    #[command(subcommand)]
    Jobs(JobCommand),
    /// Inspect measured AI fabric and request compute plans.
    #[command(subcommand)]
    Compute(ComputeCommand),
    /// Create and manage durable AI compute environments.
    #[command(subcommand, alias = "environments")]
    Env(EnvCommand),
    /// Authenticate and inspect the current user.
    #[command(subcommand)]
    Auth(AuthCommand),
    /// Show 14-day usage.
    Usage,
    /// Print the CLI version.
    Version,
    /// Print shell completion.
    Completions {
        /// Shell to generate completion for.
        #[arg(value_enum)]
        shell: ShellChoice,
    },
}

#[derive(Subcommand)]
pub enum MachineCommand {
    /// List machines.
    List {
        /// Include stopped and failed machines.
        #[arg(long)]
        all: bool,
    },
    /// Show one machine.
    Get {
        /// Allocation id.
        id: String,
    },
    /// Start a machine.
    Start {
        /// Machine profile id, e.g. gpu-rtx4090.
        #[arg(long)]
        profile: String,
        /// Optional allocation name.
        #[arg(long)]
        name: Option<String>,
    },
    /// Stop one machine or the whole fleet.
    Stop {
        /// Allocation id. Omit with --all to stop the fleet.
        id: Option<String>,
        /// Stop every active machine. Requires explicit opt-in.
        #[arg(long)]
        all: bool,
    },
}

#[derive(Subcommand)]
pub enum JobCommand {
    /// List jobs.
    List {
        /// Filter by status: queued, running, completed, failed, cancelled.
        #[arg(long)]
        status: Option<String>,
        /// Filter by AI environment id.
        #[arg(long)]
        environment: Option<String>,
    },
    /// Show one job and its measured execution report.
    Get {
        /// Job id.
        id: String,
    },
    /// Queue a job.
    Submit {
        /// Job name.
        #[arg(long)]
        name: String,
        /// Job kind.
        #[arg(long, value_enum)]
        kind: JobKind,
        /// Machine profile id. Required unless --environment is used.
        #[arg(long)]
        profile: Option<String>,
        /// Existing allocation id.
        #[arg(long)]
        allocation: Option<String>,
        /// AI environment id. Runs through AvanT without a machine allocation.
        #[arg(long)]
        environment: Option<String>,
    },
    /// Cancel a queued or running job.
    Cancel {
        /// Job id.
        id: String,
    },
    /// Requeue a finished job.
    Retry {
        /// Job id.
        id: String,
    },
}

#[derive(Subcommand)]
pub enum ComputeCommand {
    /// Show versioned AvanT contracts.
    Contracts,
    /// Show measured compute and memory pools.
    #[command(alias = "resources")]
    Capacity,
    /// Inspect artificial accelerator pools and device memory.
    Accelerators,
    /// Inspect host and device memory domains.
    Memory,
    /// Inspect distributed execution and lifecycle capabilities.
    Distributed,
    /// List durable compute plans.
    Plans,
    /// Request a side-effect-free compute plan.
    Plan {
        /// Plan name.
        #[arg(long, default_value = "cpu-ai-plan")]
        name: String,
        /// Workload id.
        #[arg(long, default_value = "cpu-matmul")]
        workload: String,
        /// Framework adapter id.
        #[arg(long, default_value = "native-cli")]
        framework: String,
        /// Requested CPU cores.
        #[arg(long, default_value_t = 2)]
        cpu_cores: u32,
        /// Requested memory in MiB.
        #[arg(long, default_value_t = 512)]
        memory_mb: i64,
        /// Requested artificial accelerator units.
        #[arg(long, default_value_t = 0)]
        accelerator_units: u32,
        /// Requested physical GPU count.
        #[arg(long, default_value_t = 0)]
        gpu_count: u32,
        /// Requested physical VRAM in MiB.
        #[arg(long, default_value_t = 0)]
        vram_mb: i64,
    },
}

#[derive(Subcommand)]
pub enum EnvCommand {
    /// List AI environments.
    List,
    /// Show one AI environment and its last AvanT decision.
    Show {
        /// Environment id.
        id: String,
    },
    /// Create an AI environment and validate it through AvanT.
    Create {
        /// Environment name.
        #[arg(long)]
        name: String,
        /// Workload id.
        #[arg(long, default_value = "cpu-matmul")]
        workload: String,
        /// Framework adapter id.
        #[arg(long, default_value = "native-cli")]
        framework: String,
        /// Requested CPU cores.
        #[arg(long, default_value_t = 2)]
        cpu_cores: u32,
        /// Requested host memory in MiB.
        #[arg(long, default_value_t = 512)]
        memory_mb: i64,
        /// Requested artificial accelerator units.
        #[arg(long, default_value_t = 0)]
        accelerator_units: u32,
        /// Requested physical GPU count.
        #[arg(long, default_value_t = 0)]
        gpu_count: u32,
        /// Requested physical VRAM in MiB.
        #[arg(long, default_value_t = 0)]
        vram_mb: i64,
        /// Matrix size for cpu-matmul training runs.
        #[arg(long, default_value_t = 128)]
        matrix_size: u32,
        /// Worker threads for cpu-matmul training runs.
        #[arg(long, default_value_t = 2)]
        threads: u32,
    },
    /// Revalidate an environment against current AvanT capacity.
    Validate {
        /// Environment id.
        id: String,
    },
    /// Queue a training job on a configured environment.
    Run {
        /// Environment id.
        id: String,
        /// Optional job name.
        #[arg(long)]
        name: Option<String>,
    },
    /// Delete an environment with no active jobs.
    Delete {
        /// Environment id.
        id: String,
    },
}

#[derive(Subcommand)]
pub enum AuthCommand {
    /// Exchange a development email for a bearer token.
    DevLogin {
        /// Email address.
        #[arg(long)]
        email: String,
        /// Display name.
        #[arg(long)]
        name: Option<String>,
        /// Save the token to the user config directory.
        #[arg(long)]
        save: bool,
    },
    /// Show the current user.
    Whoami,
    /// Remove the saved token and call logout.
    Logout,
}

#[derive(Clone, Copy, ValueEnum)]
pub enum JobKind {
    Unreal,
    Training,
    Build,
    Render,
}

impl JobKind {
    pub fn as_str(self) -> &'static str {
        match self {
            Self::Unreal => "unreal",
            Self::Training => "training",
            Self::Build => "build",
            Self::Render => "render",
        }
    }
}

#[derive(Clone, Copy, ValueEnum)]
pub enum ShellChoice {
    Bash,
    Zsh,
    Fish,
}

impl ShellChoice {
    fn shell(self) -> Shell {
        match self {
            Self::Bash => Shell::Bash,
            Self::Zsh => Shell::Zsh,
            Self::Fish => Shell::Fish,
        }
    }
}

#[cfg(unix)]
fn reset_sigpipe() {
    // Rust ignores SIGPIPE by default, which turns `zipcloud ... | head` into a panic.
    unsafe {
        libc::signal(libc::SIGPIPE, libc::SIG_DFL);
    }
}

#[cfg(not(unix))]
fn reset_sigpipe() {}

fn main() {
    reset_sigpipe();
    let args: Vec<String> = std::env::args().collect();
    if args.len() == 1 {
        logo::print_logo_if_terminal(false);
        let mut command = Cli::command();
        let _ = command.print_long_help();
        println!();
        return;
    }
    if args.len() == 2 && args[1] == "--logo" {
        logo::print_logo();
        return;
    }
    let cli = Cli::parse();
    if let Commands::Completions { shell } = &cli.command {
        let mut command = Cli::command();
        generate(
            shell.shell(),
            &mut command,
            "zipcloud",
            &mut std::io::stdout(),
        );
        return;
    }
    std::process::exit(commands::dispatch(cli));
}
