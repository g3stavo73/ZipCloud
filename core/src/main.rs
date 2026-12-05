use clap::{Parser, Subcommand};
use std::process::Command;

// ZipCloud core agent (Rust CLI).
// Talks to the C# control plane at http://localhost:5080 by default
// (ZIP_CLOUD_API env var overrides it). Uses `curl` if available;
// without it the commands print what they would have called.
const API_DEFAULT: &str = "http://localhost:5080";

const PROFILES: [(&str, &str, u32, &str, u32, f64, &str); 4] = [
    ("gpu-rtx4090", "RTX 4090", 24, "16 vCPU", 64, 0.69, "eu-west-1"),
    ("gpu-rtx3090", "RTX 3090", 24, "12 vCPU", 48, 0.44, "eu-west-1"),
    ("gpu-a100-80", "A100 SXM", 80, "32 vCPU", 128, 1.89, "eu-central-1"),
    ("cpu-build", "No GPU", 0, "32 vCPU", 128, 0.19, "eu-west-1"),
];

#[derive(Parser)]
#[command(name = "zipcloud", version, about = "ZipCloud core agent")]
struct Cli {
    #[command(subcommand)]
    command: Commands,
}

#[derive(Subcommand)]
enum Commands {
    /// Show ZipCloud status (control plane health + machines)
    Status,
    /// List machine profiles (same ids as the dashboard)
    Profiles,
    /// Start a heavy machine
    Start {
        /// Machine profile, e.g. gpu-rtx4090
        #[arg(long, default_value = "gpu-rtx4090")]
        profile: String,
    },
    /// Stop a machine (by profile id; no id stops every running machine)
    Stop {
        /// Machine / profile id, e.g. gpu-rtx4090
        #[arg(long)]
        id: Option<String>,
    },
    /// Queue a heavy job (unreal | training | build | render)
    Run {
        /// Job name
        job: String,
        /// Job kind
        #[arg(long, default_value = "unreal")]
        kind: String,
        /// Machine profile
        #[arg(long, default_value = "gpu-rtx4090")]
        profile: String,
    },
}

fn api_base() -> String {
    std::env::var("ZIP_CLOUD_API").unwrap_or_else(|_| API_DEFAULT.to_string())
}

fn api_get(path: &str) -> Option<String> {
    let url = format!("{}{}", api_base(), path);
    let out = Command::new("curl")
        .args(["-s", "--max-time", "2", &url])
        .output()
        .ok()?;
    if !out.status.success() {
        return None;
    }
    Some(String::from_utf8_lossy(&out.stdout).to_string())
}

fn api_post(path: &str, body: Option<&str>) -> Option<String> {
    let url = format!("{}{}", api_base(), path);
    let mut cmd = Command::new("curl");
    cmd.args(["-s", "--max-time", "5", "-X", "POST", &url]);
    if let Some(b) = body {
        cmd.args(["-H", "Content-Type: application/json", "-d", b]);
    }
    let out = cmd.output().ok()?;
    if !out.status.success() {
        return None;
    }
    Some(String::from_utf8_lossy(&out.stdout).to_string())
}

fn main() {
    let cli = Cli::parse();
    match cli.command {
        Commands::Status => {
            println!("ZipCloud 0.2.0 — control plane: {}", api_base());
            match api_get("/health") {
                Some(h) => println!("health: {h}"),
                None => println!("health: unreachable (is the control plane running on :5080?)"),
            }
            match api_get("/machines") {
                Some(m) => println!("machines: {m}"),
                None => println!("machines: unreachable"),
            }
        }
        Commands::Profiles => {
            for (id, gpu, vram, cpu, ram, rate, region) in PROFILES {
                println!("{id}: {gpu} {vram}GB, {cpu}, {ram}GB RAM, ${rate:.2f}/h, {region}");
            }
        }
        Commands::Start { profile } => {
            if !PROFILES.iter().any(|(id, ..)| *id == profile) {
                eprintln!("unknown profile: {profile} (see `zipcloud profiles`)");
                std::process::exit(2);
            }
            match api_post(&format!("/machines/start?profile={profile}"), None) {
                Some(r) => println!("started {profile}: {r}"),
                None => println!("control plane unreachable; would start {profile} via POST /machines/start?profile={profile}"),
            }
        }
        Commands::Stop { id } => {
            let path = match id {
                Some(i) => format!("/machines/stop?id={i}"),
                None => "/machines/stop".to_string(),
            };
            match api_post(&path, None) {
                Some(r) => println!("stopped: {r}"),
                None => println!("control plane unreachable; would stop via POST {path}"),
            }
        }
        Commands::Run { job, kind, profile } => {
            let body = format!(
                "{{\"name\":{},\"kind\":{},\"profileId\":{}}}",
                serde_json::to_string(&job).unwrap_or_else(|_| format!("\"{job}\"")),
                serde_json::to_string(&kind).unwrap_or_else(|_| format!("\"{kind}\"")),
                serde_json::to_string(&profile).unwrap_or_else(|_| format!("\"{profile}\"")),
            );
            match api_post("/jobs", Some(&body)) {
                Some(r) => println!("job queued: {r}"),
                None => println!("control plane unreachable; would queue job '{job}' via POST /jobs"),
            }
        }
    }
}
