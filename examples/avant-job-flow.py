#!/usr/bin/env python3
"""Queue a CPU job and watch the control plane execute it through AvanT."""

import json
import os
import sys
import time
import urllib.request

BASE = os.environ.get("ZIPCLOUD_API", "http://localhost:5080").rstrip("/")
PROFILE = os.environ.get("ZIPCLOUD_PROFILE", "gpu-rtx4090")


def request(method, path, body=None, token=None):
    data = json.dumps(body).encode() if body is not None else None
    req = urllib.request.Request(BASE + path, data=data, method=method)
    if body is not None:
        req.add_header("Content-Type", "application/json")
    if token:
        req.add_header("Authorization", "Bearer " + token)
    with urllib.request.urlopen(req) as response:
        raw = response.read()
        return response.status, json.loads(raw) if raw else None


def main():
    status, session = request(
        "POST",
        "/auth/dev-login",
        {"email": "avant-flow@example.com", "name": "AvanT Flow"},
    )
    token = session["accessToken"]
    print(f"login: {status}")

    status, allocation = request(
        "POST",
        f"/machines/start?profile={PROFILE}&name=avant-flow",
        None,
        token,
    )
    print(f"allocation: {status} {allocation['id']} {allocation['status']}")

    status, job = request(
        "POST",
        "/jobs",
        {
            "name": "AvanT CPU smoke",
            "kind": "training",
            "profileId": PROFILE,
            "allocationId": allocation["id"],
        },
        token,
    )
    print(f"job: {status} {job['id']} {job['status']}")

    for _ in range(60):
        time.sleep(1)
        _, jobs = request("GET", "/jobs", None, token)
        current = next(item for item in jobs if item["id"] == job["id"])
        print(f"  {current['status']} {current['progress']:.0f}%")
        if current["status"] in {"completed", "failed", "cancelled"}:
            if current.get("resultJson"):
                report = json.loads(current["resultJson"])
                print(
                    "report: "
                    f"{report.get('schema')} checksum={report.get('checksum')} "
                    f"wall_us={report.get('wall_time_us')}"
                )
            if current.get("lastError"):
                print(f"error: {current['lastError']}")
            return 0 if current["status"] == "completed" else 1

    print("timed out waiting for the job", file=sys.stderr)
    return 1


if __name__ == "__main__":
    raise SystemExit(main())
