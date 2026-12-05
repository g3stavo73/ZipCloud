#!/bin/sh
# Install the ZipCloud CLI from this checkout.
#
#   ./scripts/install-cli.sh
#   ZIPCLOUD_INSTALL_ROOT="$HOME/.local" ./scripts/install-cli.sh
#
# The script is monochrome, fails before branding on install errors, and only
# prints the ASCII mark on an interactive terminal.

set -eu

ROOT=$(CDPATH= cd -- "$(dirname -- "$0")/.." && pwd)
INSTALL_ROOT="${ZIPCLOUD_INSTALL_ROOT:-${CARGO_INSTALL_ROOT:-$HOME/.cargo}}"
CARGO="${CARGO:-cargo}"
DRY_RUN=0

usage() {
  cat <<EOF
ZipCloud CLI installer

Usage:
  install-cli.sh [options]

Options:
  --dry-run   Print the cargo install command without running it.
  -h, --help  Show this help.

Environment:
  ZIPCLOUD_INSTALL_ROOT  Install root (default: \$HOME/.cargo)
  CARGO_INSTALL_ROOT     Fallback install root
  CARGO                  Cargo executable (default: cargo)
EOF
}

while [ "$#" -gt 0 ]; do
  case "$1" in
    --dry-run)
      DRY_RUN=1
      shift
      ;;
    -h|--help)
      usage
      exit 0
      ;;
    *)
      echo "error: unknown option: $1" >&2
      exit 2
      ;;
  esac
done

if [ "$DRY_RUN" = 1 ]; then
  printf '%s\n' "would run: $CARGO install --path $ROOT/core --root $INSTALL_ROOT"
  exit 0
fi

export CARGO_TERM_COLOR=never
"$CARGO" install --path "$ROOT/core" --root "$INSTALL_ROOT"

BINARY="$INSTALL_ROOT/bin/zipcloud"
if [ -x "$BINARY" ] && [ -t 1 ]; then
  "$BINARY" --logo
fi
