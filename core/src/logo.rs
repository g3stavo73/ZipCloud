use std::io::IsTerminal;

#[derive(Clone, Copy)]
#[allow(dead_code)]
pub struct Logo {
    pub text: &'static str,
    pub width: usize,
    pub height: usize,
}

const STANDARD: &str = r#"              .--.
            .'    '.
          .'  .--.  '.
         /   /    \   \
        /   /      \   \
       /___/________\___\___________
          |=|=|=|=|=|=|=|=|=|=|    [##]
          |=|=|=|=|=|=|=|=|=|=|    [##] \
           - - - - - - - - - -     [##]  \
         .'                              \ \
        /                                 \__\
       /___________________________________\"#;

const COMPACT: &str = r#"        .--.
      .'    '.
     /  .--.  \
    /__/____\__\______
       |=|=|=|=| [##]
       |=|=|=|=| [##] \
        - - - -  [##]  \
                    \__\"#;

pub fn logo_for_columns(columns: usize) -> Logo {
    if columns >= 48 {
        Logo {
            text: STANDARD,
            width: 46,
            height: 12,
        }
    } else {
        Logo {
            text: COMPACT,
            width: 24,
            height: 8,
        }
    }
}

pub fn terminal_width() -> usize {
    if let Some(value) = std::env::var_os("COLUMNS")
        .and_then(|value| value.to_str().and_then(|text| text.parse::<usize>().ok()))
    {
        if value > 0 {
            return value;
        }
    }
    #[cfg(unix)]
    {
        let mut size: libc::winsize = unsafe { std::mem::zeroed() };
        if unsafe { libc::ioctl(1, libc::TIOCGWINSZ, &mut size) } == 0 && size.ws_col > 0 {
            return usize::from(size.ws_col);
        }
    }
    80
}

pub fn print_logo() {
    println!("{}", logo_for_columns(terminal_width()).text);
}

pub fn print_logo_if_terminal(json: bool) {
    if !json && std::io::stdout().is_terminal() {
        print_logo();
    }
}

#[cfg(test)]
mod tests {
    use super::{logo_for_columns, COMPACT, STANDARD};

    fn assert_ascii(text: &str, width: usize, height: usize) {
        assert!(!text.is_empty());
        assert!(!text.contains('\u{1b}'));
        assert!(text
            .chars()
            .all(|ch| ch == '\n' || (' '..='~').contains(&ch)));
        let lines = text.lines().collect::<Vec<_>>();
        assert_eq!(lines.len(), height);
        assert!(lines.iter().all(|line| line.len() <= width));
        assert!(text.contains('/'));
        assert!(text.contains('\\'));
        assert!(text.contains('|'));
        assert!(text.contains('-'));
        assert!(text.contains('>') || text.contains('#'));
    }

    #[test]
    fn standard_mark_is_ascii_and_keeps_zipper() {
        assert_ascii(STANDARD, 46, 12);
        assert!(STANDARD.contains("|=|=|"));
        assert!(STANDARD.contains("[##]"));
    }

    #[test]
    fn compact_mark_is_ascii_and_keeps_zipper() {
        assert_ascii(COMPACT, 24, 8);
        assert!(COMPACT.contains("|=|=|"));
        assert!(COMPACT.contains("[##]"));
    }

    #[test]
    fn width_selects_the_compact_mark() {
        assert_eq!(logo_for_columns(80).text, STANDARD);
        assert_eq!(logo_for_columns(48).text, STANDARD);
        assert_eq!(logo_for_columns(47).text, COMPACT);
        assert_eq!(logo_for_columns(30).text, COMPACT);
    }
}
