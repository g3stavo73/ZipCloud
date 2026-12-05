#!/usr/bin/env python3
"""ZipCloud provisioning helper (scaffold).

Usage:
    python3 scripts/provision.py --profile gpu-rtx4090 --dry-run
"""
import argparse


def main() -> int:
    parser = argparse.ArgumentParser(description="Provision a ZipCloud heavy machine")
    parser.add_argument("--profile", default="gpu-rtx4090")
    parser.add_argument("--dry-run", action="store_true")
    args = parser.parse_args()

    print(f"profile: {args.profile}")
    print(f"dry_run: {args.dry_run}")
    print("TODO: call the provider API (RunPod / Vast.ai) to rent the machine,")
    print("then install drivers, Unreal Engine / build tools, and register it.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
