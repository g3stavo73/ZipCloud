use clap::{Parser, Subcommand};

#[derive(Parser)]
#[command(name = "zipcloud", version, about = "ZipCloud core agent")]
struct Cli {
    #[command(subcommand)]
    command: Commands,
}

#[derive(Subcommand)]
enum Commands {
    /// Show ZipCloud status
    Status,
    /// Start a heavy machine
    Start {
        /// Machine profile, e.g. gpu-rtx4090
        #[arg(long, default_value = "gpu-rtx4090")]
        profile: String,
    },
    /// Stop the current machine
    Stop,
    /// Run a heavy job (placeholder for Unreal / training)
    Run {
        /// Job name
        job: String,
    },
}

fn main() {
    let cli = Cli::parse();
    match cli.command {
        Commands::Status => {
            println!("ZipCloud 0.1.0");
            println!("status: idle");
            println!("profile: gpu-rtx4090 (planned)");
            println!("note: cloud provider not configured yet - see infra/");
        }
        Commands::Start { profile } => {
            println!("Starting machine with profile: {profile}");
            println!("TODO: call control plane API to rent the GPU machine.");
        }
        Commands::Stop => {
            println!("Stopping machine.");
            println!("TODO: call control plane API to release the GPU machine.");
        }
        Commands::Run { job } => {
            println!("Running job: {job}");
            println!("TODO: dispatch job to the heavy machine.");
        }
    }
}
