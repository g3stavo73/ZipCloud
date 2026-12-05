use serde::de::DeserializeOwned;
use serde::{Deserialize, Serialize};
use serde_json::Value;
use std::fmt;
use std::time::Duration;

pub type ApiResult<T> = Result<T, ApiError>;

#[derive(Debug, Clone)]
pub enum ApiError {
    Usage(String),
    Transport(String),
    Auth { status: u16, message: String },
    NotFound(String),
    Conflict(String),
    Unavailable(String),
    BadRequest(String),
    Local(String),
    Http { status: u16, message: String },
    Decode(String),
}

impl ApiError {
    pub fn code(&self) -> &'static str {
        match self {
            Self::Usage(_) => "usage",
            Self::Transport(_) => "transport",
            Self::Auth { .. } => "auth",
            Self::NotFound(_) => "not_found",
            Self::Conflict(_) => "conflict",
            Self::Unavailable(_) => "unavailable",
            Self::BadRequest(_) => "bad_request",
            Self::Local(_) => "local",
            Self::Http { .. } => "api",
            Self::Decode(_) => "decode",
        }
    }

    pub fn exit_code(&self) -> i32 {
        match self {
            Self::Usage(_) => 2,
            Self::Auth { .. } => 3,
            Self::Transport(_) => 4,
            Self::NotFound(_) => 5,
            Self::Conflict(_) => 6,
            Self::Unavailable(_) => 7,
            Self::BadRequest(_) | Self::Local(_) | Self::Http { .. } | Self::Decode(_) => 1,
        }
    }

    pub fn status(&self) -> Option<u16> {
        match self {
            Self::Auth { status, .. } => Some(*status),
            Self::NotFound(_) => Some(404),
            Self::Conflict(_) => Some(409),
            Self::Unavailable(_) => Some(503),
            Self::BadRequest(_) => Some(400),
            Self::Http { status, .. } => Some(*status),
            _ => None,
        }
    }
}

impl fmt::Display for ApiError {
    fn fmt(&self, formatter: &mut fmt::Formatter<'_>) -> fmt::Result {
        match self {
            Self::Usage(message)
            | Self::Transport(message)
            | Self::NotFound(message)
            | Self::Conflict(message)
            | Self::Unavailable(message)
            | Self::BadRequest(message)
            | Self::Local(message)
            | Self::Decode(message) => formatter.write_str(message),
            Self::Auth { message, .. } => formatter.write_str(message),
            Self::Http { status, message } => {
                write!(formatter, "control plane returned {status}: {message}")
            }
        }
    }
}

pub struct Client {
    agent: ureq::Agent,
    base: String,
    token: Option<String>,
}

impl Client {
    pub fn new(base: &str, token: Option<&str>, timeout_seconds: u64) -> Self {
        let config = ureq::Agent::config_builder()
            .timeout_global(Some(Duration::from_secs(timeout_seconds.max(1))))
            .http_status_as_error(false)
            .build();
        Self {
            agent: ureq::Agent::new_with_config(config),
            base: base.trim_end_matches('/').to_string(),
            token: token.map(str::to_string),
        }
    }

    pub fn base(&self) -> &str {
        &self.base
    }

    pub fn has_token(&self) -> bool {
        self.token.is_some()
    }

    pub fn get<T: DeserializeOwned>(&self, path: &str) -> ApiResult<T> {
        let value = self.get_value(path)?;
        serde_json::from_value(value).map_err(|error| ApiError::Decode(error.to_string()))
    }

    pub fn get_value(&self, path: &str) -> ApiResult<Value> {
        let url = self.url(path);
        let mut request = self.agent.get(&url).header("Accept", "application/json");
        if let Some(token) = &self.token {
            request = request.header("Authorization", format!("Bearer {token}"));
        }
        let response = request.call().map_err(transport_error)?;
        decode_response(response)
    }

    pub fn post<T: DeserializeOwned, B: Serialize>(&self, path: &str, body: &B) -> ApiResult<T> {
        let value = self.post_value(path, Some(body))?;
        serde_json::from_value(value).map_err(|error| ApiError::Decode(error.to_string()))
    }

    pub fn post_empty<T: DeserializeOwned>(&self, path: &str) -> ApiResult<T> {
        let value = self.post_value::<Value>(path, None)?;
        serde_json::from_value(value).map_err(|error| ApiError::Decode(error.to_string()))
    }

    pub fn delete_empty(&self, path: &str) -> ApiResult<Value> {
        let url = self.url(path);
        let mut request = self.agent.delete(&url).header("Accept", "application/json");
        if let Some(token) = &self.token {
            request = request.header("Authorization", format!("Bearer {token}"));
        }
        let response = request.call().map_err(transport_error)?;
        decode_response(response)
    }

    fn post_value<B: Serialize>(&self, path: &str, body: Option<&B>) -> ApiResult<Value> {
        let url = self.url(path);
        let mut request = self
            .agent
            .post(&url)
            .header("Accept", "application/json")
            .header("Content-Type", "application/json");
        if let Some(token) = &self.token {
            request = request.header("Authorization", format!("Bearer {token}"));
        }
        let response = match body {
            Some(body) => request.send_json(body),
            None => request.send_empty(),
        }
        .map_err(transport_error)?;
        decode_response(response)
    }

    fn url(&self, path: &str) -> String {
        format!("{}{}", self.base, path)
    }
}

fn transport_error(error: ureq::Error) -> ApiError {
    ApiError::Transport(match error {
        ureq::Error::Timeout(_) => "request timed out".to_string(),
        ureq::Error::HostNotFound => "control plane host was not found".to_string(),
        ureq::Error::BadUri(uri) => format!("invalid control-plane URL: {uri}"),
        other => other.to_string(),
    })
}

fn decode_response(mut response: ureq::http::Response<ureq::Body>) -> ApiResult<Value> {
    let status = response.status().as_u16();
    let text = response
        .body_mut()
        .read_to_string()
        .map_err(|error| ApiError::Transport(error.to_string()))?;
    if !(200..300).contains(&status) {
        return Err(error_from_response(status, &text));
    }
    if text.trim().is_empty() {
        return Ok(Value::Null);
    }
    serde_json::from_str(&text).map_err(|error| ApiError::Decode(error.to_string()))
}

fn error_from_response(status: u16, text: &str) -> ApiError {
    let message = serde_json::from_str::<Value>(text)
        .ok()
        .and_then(|value| {
            value
                .get("error")
                .and_then(Value::as_str)
                .map(str::to_string)
        })
        .filter(|message| !message.is_empty())
        .unwrap_or_else(|| {
            let trimmed = text.trim();
            if trimmed.is_empty() {
                format!("HTTP {status}")
            } else {
                trimmed.to_string()
            }
        });
    let message = match (status, message.as_str()) {
        (401, "HTTP 401") => {
            "authentication required; the control plane rejected the bearer token".to_string()
        }
        (403, "HTTP 403") => "authorization denied".to_string(),
        _ => message,
    };
    match status {
        401 | 403 => ApiError::Auth { status, message },
        404 => ApiError::NotFound(message),
        409 => ApiError::Conflict(message),
        400 | 422 => ApiError::BadRequest(message),
        503 => ApiError::Unavailable(message),
        _ => ApiError::Http { status, message },
    }
}

pub fn encode(value: &str) -> String {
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

#[derive(Debug, Clone, Deserialize, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct Health {
    pub service: String,
    pub status: String,
    pub version: String,
    #[serde(default)]
    pub providers: Vec<ProviderStatus>,
    #[serde(default)]
    pub auth_required: bool,
    #[serde(default)]
    pub job_execution: bool,
}

#[derive(Debug, Clone, Deserialize, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct ProviderStatus {
    pub name: String,
    #[serde(default)]
    pub available: bool,
    #[serde(default)]
    pub configured: bool,
    #[serde(default)]
    pub last_checked_at: Option<String>,
    #[serde(default)]
    pub last_error: Option<String>,
    #[serde(default)]
    pub consecutive_failures: i64,
}

#[derive(Debug, Clone, Deserialize, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct Profile {
    pub id: String,
    pub name: String,
    #[serde(default)]
    pub gpu: String,
    #[serde(default)]
    pub vram_gb: i64,
    #[serde(default)]
    pub cpu: String,
    #[serde(default)]
    pub ram_gb: i64,
    #[serde(default)]
    pub storage_gb: i64,
    #[serde(default)]
    pub hourly_rate: f64,
    #[serde(default)]
    pub region: String,
    #[serde(default)]
    pub available: bool,
    #[serde(default)]
    pub requestable: bool,
    #[serde(default)]
    pub availability_source: String,
}

#[derive(Debug, Clone, Deserialize, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct Machine {
    pub id: String,
    pub profile_id: String,
    pub name: String,
    pub status: String,
    #[serde(default)]
    pub provider: String,
    #[serde(default)]
    pub provider_instance_id: Option<String>,
    #[serde(default)]
    pub region: String,
    #[serde(default)]
    pub gpu: String,
    #[serde(default)]
    pub vram_gb: i64,
    #[serde(default)]
    pub cpu: String,
    #[serde(default)]
    pub ram_gb: i64,
    #[serde(default)]
    pub storage_gb: i64,
    #[serde(default)]
    pub hourly_rate: f64,
    #[serde(default)]
    pub created_at: String,
    #[serde(default)]
    pub started_at: Option<String>,
    #[serde(default)]
    pub stopped_at: Option<String>,
    #[serde(default)]
    pub last_error: Option<String>,
}

#[derive(Debug, Clone, Deserialize, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct Job {
    pub id: String,
    pub name: String,
    pub kind: String,
    pub profile_id: String,
    #[serde(default)]
    pub allocation_id: Option<String>,
    pub status: String,
    #[serde(default)]
    pub progress: f64,
    #[serde(default)]
    pub queued_at: String,
    #[serde(default)]
    pub started_at: Option<String>,
    #[serde(default)]
    pub finished_at: Option<String>,
    #[serde(default)]
    pub cost: f64,
    #[serde(default)]
    pub last_error: Option<String>,
    #[serde(default)]
    pub result_json: Option<String>,
    #[serde(default)]
    pub environment_id: Option<String>,
}

#[derive(Debug, Clone, Deserialize, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct Environment {
    pub id: String,
    pub name: String,
    #[serde(default)]
    pub workload: String,
    #[serde(default)]
    pub framework: String,
    #[serde(default)]
    pub cpu_cores: i64,
    #[serde(default)]
    pub memory_mb: i64,
    #[serde(default)]
    pub accelerator_units: i64,
    #[serde(default)]
    pub gpu_count: i64,
    #[serde(default)]
    pub vram_mb: i64,
    #[serde(default)]
    pub matrix_size: i64,
    #[serde(default)]
    pub threads: i64,
    pub status: String,
    #[serde(default)]
    pub plan_id: String,
    #[serde(default)]
    pub reasons: Vec<String>,
    #[serde(default)]
    pub plan_json: String,
    #[serde(default)]
    pub created_at: String,
    #[serde(default)]
    pub updated_at: String,
    #[serde(default)]
    pub validated_at: Option<String>,
}

#[derive(Debug, Clone, Deserialize, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct ComputeCapacity {
    pub schema: String,
    #[serde(default)]
    pub generated_at: String,
    #[serde(default)]
    pub source: String,
    #[serde(default)]
    pub avant_schema: String,
    #[serde(default)]
    pub logical_cores: i64,
    #[serde(default)]
    pub host_memory_total_bytes: i64,
    #[serde(default)]
    pub host_memory_available_bytes: i64,
    #[serde(default)]
    pub compute_pools: Vec<ComputePool>,
    #[serde(default)]
    pub memory_pools: Vec<MemoryPool>,
    #[serde(default)]
    pub framework_adapters: Vec<FrameworkAdapter>,
    #[serde(default)]
    pub workloads: Vec<String>,
    #[serde(default)]
    pub distributed_execution: bool,
    #[serde(default)]
    pub reservations: bool,
    #[serde(default)]
    pub cancellation: bool,
    #[serde(default)]
    pub telemetry: String,
    #[serde(default)]
    pub limitations: Vec<String>,
}

#[derive(Debug, Clone, Deserialize, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct ComputePool {
    pub id: String,
    #[serde(default)]
    pub kind: String,
    #[serde(default)]
    pub unit: String,
    #[serde(default)]
    pub backend: String,
    #[serde(default)]
    pub source: String,
    #[serde(default)]
    pub physical_source: String,
    #[serde(default)]
    pub total_units: i64,
    #[serde(default)]
    pub available_units: i64,
    #[serde(default)]
    pub available: bool,
    #[serde(default)]
    pub workloads: Vec<String>,
    #[serde(default)]
    pub framework_adapters: Vec<String>,
    #[serde(default)]
    pub detail: String,
}

#[derive(Debug, Clone, Deserialize, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct MemoryPool {
    pub id: String,
    #[serde(default)]
    pub domain: String,
    #[serde(default)]
    pub source: String,
    #[serde(default)]
    pub total_bytes: i64,
    #[serde(default)]
    pub available_bytes: i64,
    #[serde(default)]
    pub available: bool,
    #[serde(default)]
    pub virtualized: bool,
    #[serde(default)]
    pub detail: String,
}

#[derive(Debug, Clone, Deserialize, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct FrameworkAdapter {
    pub id: String,
    #[serde(default)]
    pub status: String,
    #[serde(default)]
    pub detail: String,
}

#[derive(Debug, Clone, Deserialize, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct ComputePlan {
    pub id: String,
    pub name: String,
    pub workload: String,
    pub framework: String,
    pub cpu_cores: i64,
    pub memory_mb: i64,
    #[serde(default)]
    pub accelerator_units: i64,
    #[serde(default)]
    pub gpu_count: i64,
    #[serde(default)]
    pub vram_mb: i64,
    pub status: String,
    #[serde(default)]
    pub reasons: Vec<String>,
    #[serde(default)]
    pub plan_json: String,
    #[serde(default)]
    pub created_at: String,
}

#[derive(Debug, Clone, Deserialize, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct ComputeContracts {
    pub schema: String,
    #[serde(default)]
    pub avant_contracts: Vec<String>,
    #[serde(default)]
    pub workloads: Vec<ContractItem>,
    #[serde(default)]
    pub frameworks: Vec<ContractItem>,
    #[serde(default)]
    pub artificial_accelerators: Option<ContractItem>,
    #[serde(default)]
    pub environments: Option<ContractItem>,
    #[serde(default)]
    pub distributed: Option<ContractItem>,
}

#[derive(Debug, Clone, Deserialize, Serialize)]
pub struct ContractItem {
    #[serde(default)]
    pub id: String,
    #[serde(default)]
    pub status: String,
    #[serde(default)]
    pub detail: String,
}

#[derive(Debug, Clone, Deserialize, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct UsageDay {
    pub date: String,
    pub label: String,
    pub hours: f64,
    pub cost: f64,
    pub jobs: i64,
}

#[derive(Debug, Clone, Deserialize, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct AuthResponse {
    pub access_token: String,
    pub expires_in: i64,
    pub user: User,
}

#[derive(Debug, Clone, Deserialize, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct User {
    pub id: String,
    pub email: String,
    pub name: String,
    #[serde(default)]
    pub provider: String,
    #[serde(default)]
    pub tenant_id: String,
}

#[cfg(test)]
mod tests {
    use super::{encode, error_from_response, ApiError, Environment};
    use std::io::{Read, Write};
    use std::net::TcpListener;
    use std::thread;

    #[test]
    fn encodes_query_values() {
        assert_eq!(encode("gpu-rtx4090"), "gpu-rtx4090");
        assert_eq!(encode("a b&c"), "a%20b%26c");
    }

    #[test]
    fn maps_http_errors() {
        assert!(matches!(
            error_from_response(401, r#"{"error":"token required"}"#),
            ApiError::Auth { status: 401, message } if message == "token required"
        ));
        assert!(matches!(
            error_from_response(404, "missing"),
            ApiError::NotFound(message) if message == "missing"
        ));
        assert!(matches!(
            error_from_response(503, r#"{"error":"AvanT missing"}"#),
            ApiError::Unavailable(message) if message == "AvanT missing"
        ));
    }

    #[test]
    fn decodes_an_environment_contract() {
        let environment: Environment = serde_json::from_str(
            r#"{
                "id":"env-1",
                "name":"train-small",
                "workload":"cpu-matmul",
                "framework":"native-cli",
                "cpuCores":2,
                "memoryMb":512,
                "acceleratorUnits":0,
                "gpuCount":0,
                "vramMb":0,
                "matrixSize":128,
                "threads":2,
                "status":"configured",
                "planId":"plan-1",
                "reasons":["fits"],
                "planJson":"{}",
                "createdAt":"2026-12-05T00:00:00Z",
                "updatedAt":"2026-12-05T00:00:00Z",
                "validatedAt":"2026-12-05T00:00:00Z"
            }"#,
        )
        .expect("environment");
        assert_eq!(environment.id, "env-1");
        assert_eq!(environment.status, "configured");
        assert_eq!(environment.matrix_size, 128);
        assert_eq!(environment.plan_id, "plan-1");
    }

    #[test]
    fn deletes_a_resource() {
        let listener = TcpListener::bind("127.0.0.1:0").expect("bind");
        let address = listener.local_addr().expect("address");
        let server = thread::spawn(move || {
            let (mut stream, _) = listener.accept().expect("accept");
            let mut request = [0_u8; 4096];
            let read = stream.read(&mut request).expect("read");
            let request = String::from_utf8_lossy(&request[..read]).to_string();
            assert!(request.starts_with("DELETE /environments/env-1 "));
            let response =
                "HTTP/1.1 204 No Content\r\nContent-Length: 0\r\nConnection: close\r\n\r\n";
            stream.write_all(response.as_bytes()).expect("write");
        });
        let client = super::Client::new(&format!("http://{address}"), None, 5);
        let value = client.delete_empty("/environments/env-1").expect("delete");
        assert!(value.is_null());
        server.join().expect("server");
    }

    #[test]
    fn posts_json_and_decodes_created_resource() {
        let listener = TcpListener::bind("127.0.0.1:0").expect("bind");
        let address = listener.local_addr().expect("address");
        let server = thread::spawn(move || {
            let (mut stream, _) = listener.accept().expect("accept");
            let mut buffer = Vec::new();
            let header_end = loop {
                let mut chunk = [0_u8; 1024];
                let read = stream.read(&mut chunk).expect("read");
                assert!(read > 0, "client closed before headers");
                buffer.extend_from_slice(&chunk[..read]);
                if let Some(position) = buffer.windows(4).position(|window| window == b"\r\n\r\n") {
                    break position + 4;
                }
            };
            let headers = String::from_utf8_lossy(&buffer[..header_end]).to_ascii_lowercase();
            assert!(headers.starts_with("post /jobs "));
            let length = headers
                .lines()
                .find_map(|line| line.strip_prefix("content-length:"))
                .and_then(|value| value.trim().parse::<usize>().ok())
                .expect("content length");
            while buffer.len() < header_end + length {
                let mut chunk = [0_u8; 1024];
                let read = stream.read(&mut chunk).expect("read body");
                assert!(read > 0, "client closed before body");
                buffer.extend_from_slice(&chunk[..read]);
            }
            let body =
                String::from_utf8_lossy(&buffer[header_end..header_end + length]).to_string();
            assert!(body.contains(r#""name": "demo""#), "body={body}");
            let body = r#"{"id":"job-1","name":"demo","kind":"training","profileId":"gpu-rtx4090","status":"queued","progress":0,"queuedAt":"2026-12-05T00:00:00Z","cost":0}"#;
            let response = format!(
                "HTTP/1.1 201 Created\r\nContent-Type: application/json\r\nContent-Length: {}\r\nConnection: close\r\n\r\n{}",
                body.len(),
                body
            );
            stream.write_all(response.as_bytes()).expect("write");
        });
        let client = super::Client::new(&format!("http://{address}"), None, 5);
        let job: super::Job = client
            .post(
                "/jobs",
                &serde_json::json!({"name": "demo", "kind": "training"}),
            )
            .expect("job");
        assert_eq!(job.id, "job-1");
        assert_eq!(job.status, "queued");
        server.join().expect("server");
    }

    #[test]
    fn reads_health_and_sends_bearer_token() {
        let listener = TcpListener::bind("127.0.0.1:0").expect("bind");
        let address = listener.local_addr().expect("address");
        let server = thread::spawn(move || {
            for _ in 0..1 {
                let (mut stream, _) = listener.accept().expect("accept");
                let mut request = [0_u8; 4096];
                let read = stream.read(&mut request).expect("read");
                let request = String::from_utf8_lossy(&request[..read]).to_string();
                let lower = request.to_ascii_lowercase();
                assert!(request.starts_with("GET /health "));
                assert!(lower.contains("authorization: bearer test-token"));
                let body = r#"{"service":"zipcloud-control","status":"ok","version":"0.5.0","providers":[],"authRequired":true}"#;
                let response = format!(
                    "HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: {}\r\nConnection: close\r\n\r\n{}",
                    body.len(),
                    body
                );
                stream.write_all(response.as_bytes()).expect("write");
            }
        });
        let client = super::Client::new(&format!("http://{address}"), Some("test-token"), 5);
        let health: super::Health = client.get("/health").expect("health");
        assert_eq!(health.version, "0.5.0");
        assert!(health.auth_required);
        server.join().expect("server");
    }
}
