use std::process::{Command, Output};

fn run(args: &[&str], columns: &str) -> Output {
    Command::new(env!("CARGO_BIN_EXE_zipcloud"))
        .args(args)
        .env("COLUMNS", columns)
        .env_remove("NO_COLOR")
        .output()
        .expect("zipcloud should run")
}

fn assert_ascii_stdout(output: &Output, max_width: usize) {
    assert!(
        output.status.success(),
        "stderr: {}",
        String::from_utf8_lossy(&output.stderr)
    );
    let text = String::from_utf8(output.stdout.clone()).expect("stdout is UTF-8");
    assert!(!text.contains('\u{1b}'), "stdout contains ANSI");
    assert!(text.is_ascii(), "stdout contains non-ASCII");
    assert!(text.lines().all(|line| line.len() <= max_width));
}

#[test]
fn logo_is_ascii_and_keeps_cloud_and_zipper() {
    let output = run(&["--logo"], "80");
    assert_ascii_stdout(&output, 46);
    let text = String::from_utf8(output.stdout).unwrap();
    assert!(text.contains(".--."));
    assert!(text.contains("|=|=|"));
    assert!(text.contains("[##]"));
}

#[test]
fn narrow_columns_select_compact_logo() {
    let output = run(&["--logo"], "30");
    assert_ascii_stdout(&output, 24);
    let text = String::from_utf8(output.stdout).unwrap();
    assert!(text.lines().count() == 8);
    assert!(text.contains("|=|=|"));
    assert!(text.contains("[##]"));
}

#[test]
fn no_args_piped_output_does_not_print_the_logo() {
    let output = run(&[], "30");
    assert!(output.status.success());
    let text = String::from_utf8(output.stdout).unwrap();
    assert!(!text.contains("[##]"));
    assert!(!text.contains("|=|=|"));
    assert!(!text.contains('\u{1b}'));
}

#[test]
fn help_is_monochrome() {
    let output = run(&["--help"], "80");
    assert_ascii_stdout(&output, 200);
    assert!(String::from_utf8(output.stdout).unwrap().contains("Usage:"));
}

#[test]
fn json_errors_do_not_include_the_logo() {
    let output = Command::new(env!("CARGO_BIN_EXE_zipcloud"))
        .args(["--json", "--api", "http://127.0.0.1:1", "status"])
        .env("COLUMNS", "80")
        .output()
        .expect("zipcloud should run");
    assert!(!output.status.success());
    let stdout = String::from_utf8(output.stdout).unwrap();
    let stderr = String::from_utf8(output.stderr).unwrap();
    assert!(stdout.is_empty(), "stdout: {stdout}");
    assert!(stderr.contains("zipcloud.cli.error/v1"), "stderr: {stderr}");
    assert!(!stderr.contains("[##]"));
    assert!(!stderr.contains("|=|=|"));
    assert!(!stderr.contains('\u{1b}'));
}
