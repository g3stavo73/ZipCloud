use crate::api::ApiError;
use serde::Serialize;
use serde_json::json;
use std::io::IsTerminal;

pub struct Output {
    pub json: bool,
    color: bool,
}

impl Output {
    pub fn new(json: bool, no_color: bool) -> Self {
        let color = !json
            && !no_color
            && std::env::var_os("NO_COLOR").is_none()
            && std::io::stdout().is_terminal();
        Self { json, color }
    }

    pub fn print_json<T: Serialize>(&self, value: &T) {
        match serde_json::to_string_pretty(value) {
            Ok(text) => println!("{text}"),
            Err(error) => eprintln!("error: could not encode JSON: {error}"),
        }
    }

    pub fn line(&self, text: &str) {
        if !self.json {
            println!("{text}");
        }
    }

    pub fn title(&self, text: &str) {
        if !self.json {
            println!("{}", self.paint("1;36", text));
        }
    }

    pub fn section(&self, text: &str) {
        if !self.json {
            println!("\n{}", self.paint("1", text));
        }
    }

    pub fn kv(&self, pairs: &[(&str, String)]) {
        if self.json {
            return;
        }
        let width = pairs.iter().map(|(key, _)| key.len()).max().unwrap_or(0);
        for (key, value) in pairs {
            println!("{}  {value}", self.paint("2", &format!("{key:<width$}")));
        }
    }

    pub fn table(&self, headers: &[&str], rows: &[Vec<String>]) {
        if self.json {
            return;
        }
        if rows.is_empty() {
            println!("{}", self.paint("2", "(none)"));
            return;
        }
        let mut widths: Vec<usize> = headers.iter().map(|header| header.len()).collect();
        for row in rows {
            for (index, cell) in row.iter().enumerate() {
                if index < widths.len() {
                    widths[index] = widths[index].max(visible_len(cell));
                }
            }
        }
        print_row(
            headers
                .iter()
                .map(|header| self.paint("1", header))
                .collect(),
            &widths,
        );
        let separator = widths
            .iter()
            .map(|width| "-".repeat(*width))
            .collect::<Vec<_>>()
            .join("  ");
        println!("{}", self.paint("2", &separator));
        for row in rows {
            print_row(row.clone(), &widths);
        }
    }

    pub fn error(&self, error: &ApiError) {
        if self.json {
            eprintln!(
                "{}",
                json!({
                    "schema": "zipcloud.cli.error/v1",
                    "code": error.code(),
                    "message": error.to_string(),
                    "status": error.status(),
                })
            );
            return;
        }
        eprintln!("{} {error}", self.paint("1;31", "error:"));
        if matches!(error, ApiError::Auth { .. }) {
            eprintln!(
                "{}",
                self.paint(
                    "2",
                    "hint: pass --token, set ZIPCLOUD_TOKEN, or run 'zipcloud auth dev-login --email you@example.com --save'."
                )
            );
        }
        if matches!(error, ApiError::Transport(_)) {
            eprintln!(
                "{}",
                self.paint(
                    "2",
                    "hint: check --api or ZIPCLOUD_API and that the control plane is running."
                )
            );
        }
    }

    pub fn status(&self, status: &str) -> String {
        let color = match status {
            "ok" | "running" | "available" | "feasible" | "completed" | "configured" => "32",
            "starting" | "stopping" | "queued" | "provisioning" => "33",
            "failed" | "unavailable" | "rejected" | "cancelled" | "lost" => "31",
            _ => "0",
        };
        self.paint(color, status)
    }

    pub fn success(&self, text: &str) {
        if !self.json {
            println!("{}", self.paint("32", text));
        }
    }

    pub fn warning(&self, text: &str) {
        if !self.json {
            eprintln!("{} {text}", self.paint("1;33", "warning:"));
        }
    }

    fn paint(&self, code: &str, text: &str) -> String {
        if self.color && code != "0" {
            format!("\x1b[{code}m{text}\x1b[0m")
        } else {
            text.to_string()
        }
    }
}

fn print_row(row: Vec<String>, widths: &[usize]) {
    for (index, width) in widths.iter().enumerate() {
        let cell = row.get(index).map(String::as_str).unwrap_or("");
        print!("{cell}");
        let padding = width.saturating_sub(visible_len(cell));
        if index + 1 < widths.len() {
            print!("{}  ", " ".repeat(padding));
        }
    }
    println!();
}

fn visible_len(text: &str) -> usize {
    let mut length = 0;
    let mut chars = text.chars().peekable();
    while let Some(ch) = chars.next() {
        if ch == '\x1b' && chars.peek() == Some(&'[') {
            chars.next();
            for code in chars.by_ref() {
                if code.is_ascii_alphabetic() {
                    break;
                }
            }
        } else {
            length += 1;
        }
    }
    length
}

pub fn human_bytes(bytes: i64) -> String {
    let bytes = bytes.max(0) as f64;
    const KIB: f64 = 1024.0;
    const MIB: f64 = KIB * 1024.0;
    const GIB: f64 = MIB * 1024.0;
    if bytes >= GIB {
        format!("{:.1} GiB", bytes / GIB)
    } else if bytes >= MIB {
        format!("{:.1} MiB", bytes / MIB)
    } else if bytes >= KIB {
        format!("{:.1} KiB", bytes / KIB)
    } else {
        format!("{bytes:.0} B")
    }
}

pub fn money(value: f64) -> String {
    format!("${value:.2}")
}

pub fn short_id(id: &str) -> String {
    if id.chars().count() <= 14 {
        return id.to_string();
    }
    let prefix: String = id.chars().take(13).collect();
    format!("{prefix}…")
}

pub fn short_time(value: &str) -> String {
    if value.is_empty() {
        return "-".to_string();
    }
    let normalized = value.replace('T', " ");
    normalized.chars().take(16).collect()
}

#[cfg(test)]
mod tests {
    use super::{human_bytes, money, short_id, short_time, visible_len};

    #[test]
    fn formats_bytes() {
        assert_eq!(human_bytes(0), "0 B");
        assert_eq!(human_bytes(1536), "1.5 KiB");
        assert_eq!(human_bytes(2 * 1024 * 1024), "2.0 MiB");
    }

    #[test]
    fn formats_short_values() {
        assert_eq!(money(0.69), "$0.69");
        assert_eq!(short_time("2026-12-05T18:40:00+00:00"), "2026-12-05 18:40");
        assert_eq!(short_id("alloc-1234567890abcdef"), "alloc-1234567…");
    }

    #[test]
    fn ignores_ansi_sequences_in_width() {
        assert_eq!(visible_len("\x1b[32mrunning\x1b[0m"), 7);
    }
}
