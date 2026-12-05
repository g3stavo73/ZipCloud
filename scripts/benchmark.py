#!/usr/bin/env python3
"""ZipCloud benchmark helper (scaffold).

Measures a simple CPU/GPU placeholder workload and prints the result as JSON.
Real Unreal / training benchmarks are TODO.
"""
import json
import time


def main() -> None:
    start = time.perf_counter()
    total = sum(i * i for i in range(1_000_000))
    elapsed = time.perf_counter() - start
    print(json.dumps({"workload": "cpu-sum-1m", "result": total, "seconds": round(elapsed, 3)}))


if __name__ == "__main__":
    main()
