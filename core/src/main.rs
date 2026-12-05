use clap::{Parser, Subcommand};
use std::process::Command;

// ZipCloud core agent (Rust CLI).
// Talks to the C# control plane at http://localhost:5080 by default
// (ZIP_CLOUD_API env var overrides it). Uses `curl` if available;
// without it the commands print what they would have called.
const API_DEFAULT: &str = "http://localhost:5080";

const PROFILES: [(&str, &str, u32, &str, u32, f64, &str); 4] = [
    (
        "gpu-rtx4090",
        "RTX 4090",
        24,
        "16 vCPU",
        64,
        0.69,
        "eu-west-1",
    ),
    (
        "gpu-rtx3090",
        "RTX 3090",
        24,
        "12 vCPU",
        48,
        0.44,
        "eu-west-1",
    ),
    (
        "gpu-a100-80",
        "A100 SXM",
        80,
        "32 vCPU",
        128,
        1.89,
        "eu-central-1",
    ),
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

fn encode(value: &str) -> String {
    value
        .bytes()
        .map(|byte| match byte {
            b'A'..=b'Z' | b'a'..=b'z' | b'0'..=b'9' | b'-' | b'_' | b'.' | b'~' => {
                (byte as char).to_string()
            }
            _ => format!("%{byte:02X}"),
        })
        .collect()
}

fn run_curl(cmd: &mut Command) -> Result<String, String> {
    let out = cmd.output().map_err(|error| error.to_string())?;
    let body = String::from_utf8_lossy(&out.stdout).trim().to_string();
    if out.status.success() {
        return Ok(body);
    }
    let stderr = String::from_utf8_lossy(&out.stderr).trim().to_string();
    Err(if !body.is_empty() {
        body
    } else if !stderr.is_empty() {
        stderr
    } else {
        format!("curl exited with {}", out.status)
    })
}

fn api_get(path: &str) -> Result<String, String> {
    let url = format!("{}{}", api_base(), path);
    let mut cmd = Command::new("curl");
    cmd.args(["-sS", "--fail-with-body", "--max-time", "2", &url]);
    run_curl(&mut cmd)
}

fn api_post(path: &str, body: Option<&str>) -> Result<String, String> {
    let url = format!("{}{}", api_base(), path);
    let mut cmd = Command::new("curl");
    cmd.args([
        "-sS",
        "--fail-with-body",
        "--max-time",
        "5",
        "-X",
        "POST",
        &url,
    ]);
    if let Some(b) = body {
        cmd.args(["-H", "Content-Type: application/json", "-d", b]);
    }
    run_curl(&mut cmd)
}

fn main() {
    let cli = Cli::parse();
    match cli.command {
        Commands::Status => {
            println!("ZipCloud 0.2.0 — control plane: {}", api_base());
            match api_get("/health") {
                Ok(h) => println!("health: {h}"),
                Err(error) => println!("health: {error}"),
            }
            match api_get("/machines") {
                Ok(m) => println!("machines: {m}"),
                Err(error) => println!("machines: {error}"),
            }
        }
        Commands::Profiles => {
            for (id, gpu, vram, cpu, ram, rate, region) in PROFILES {
                println!("{id}: {gpu} {vram}GB, {cpu}, {ram}GB RAM, ${rate:.2}/h, {region}");
            }
        }
        Commands::Start { profile } => {
            if !PROFILES.iter().any(|(id, ..)| *id == profile.as_str()) {
                eprintln!("unknown profile: {profile} (see `zipcloud profiles`)");
                std::process::exit(2);
            }
            match api_post(
                &format!("/machines/start?profile={}", encode(&profile)),
                None,
            ) {
                Ok(r) => println!("started {profile}: {r}"),
                Err(error) => println!("could not start {profile}: {error}"),
            }
        }
        Commands::Stop { id } => {
            let path = match id {
                Some(i) => format!("/machines/stop?id={}", encode(&i)),
                None => "/machines/stop?all=true".to_string(),
            };
            match api_post(&path, None) {
                Ok(r) => println!("stopped: {r}"),
                Err(error) => println!("could not stop: {error}"),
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
                Ok(r) => println!("job queued: {r}"),
                Err(error) => println!("could not queue job '{job}': {error}"),
            }
        }
    }
}

#[cfg(test)]
mod tests {
    use super::encode;

    #[test]
    fn encodes_query_values() {
        assert_eq!(encode("gpu-rtx4090"), "gpu-rtx4090");
        assert_eq!(encode("a b&c"), "a%20b%26c");
    }
}
