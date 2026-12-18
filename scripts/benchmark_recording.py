#!/usr/bin/env python3
"""Time fresh Release recorder processes and compare complete replay files."""

import argparse
import base64
import hashlib
import json
import statistics
import subprocess
import tempfile
import time
from pathlib import Path


def measure(dll, route):
    with tempfile.TemporaryDirectory() as directory:
        command = ["dotnet", dll, "--record", directory]
        if route != "production":
            command.append("--" + route)
        start = time.perf_counter()
        result = subprocess.run(command, check=True, stdout=subprocess.PIPE, text=True)
        elapsed = time.perf_counter() - start
        data = (Path(directory) / "campaign.replay.json").read_bytes()
        replay = json.loads(data)
        ticks = sum(s["Ticks"] for s in replay["Segments"])
        if not ticks or len(base64.b64decode(replay["TickProof"], validate=True)) != ticks * 8:
            raise ValueError("Expected one eight-byte proof per tick")
        print(result.stdout.splitlines()[-1], flush=True)
        return elapsed, hashlib.sha256(data).hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--runs", type=int, default=3)
    parser.add_argument("--route", choices=["production", "opening", "opening-award", "trade-led",
                                           "frontier-recovery"], default="production")
    parser.add_argument("--expect", help="SHA-256 of the baseline replay")
    args = parser.parse_args()
    if args.runs < 1:
        parser.error("--runs must be positive")
    project = Path(__file__).resolve().parents[1] / "tests/FarClaim.Scenarios"
    subprocess.run(["dotnet", "build", project, "-c", "Release"], check=True)
    dll = project / "bin/Release/net10.0/FarClaim.Scenarios.dll"
    expected = args.expect
    samples = []
    for i in range(args.runs):
        elapsed, digest = measure(dll, args.route)
        print(f"Run {i + 1}: {elapsed:.6f} s, SHA-256 {digest}", flush=True)
        if expected is not None and digest != expected:
            raise SystemExit(f"Replay differs from {expected}")
        expected = digest
        samples.append(elapsed)
    print(f"{args.route} median {statistics.median(samples):.6f} s")


if __name__ == "__main__":
    main()
