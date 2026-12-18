#!/usr/bin/env python3
"""Black-box regression checks for the FarClaim.Scenarios runner workflow."""

from __future__ import annotations

import json
import os
from pathlib import Path
import select
import shutil
import signal
import subprocess
import sys
import tempfile
import time

ROOT = Path(__file__).resolve().parents[1]
ENV = {**os.environ, "DOTNET_NOLOGO": "1", "DOTNET_CLI_TELEMETRY_OPTOUT": "1"}
IGNORE = shutil.ignore_patterns(".git", ".afk", "ui-workand", "site", ".venv", "__pycache__", "bin", "obj")


def build(project_dir: Path) -> Path:
    result = subprocess.run(
        ["dotnet", "build", "tests/FarClaim.Scenarios", "-c", "Release", "--nologo", "-v:q"],
        cwd=project_dir, env=ENV, capture_output=True, text=True, timeout=180,
    )
    if result.returncode != 0:
        raise AssertionError(f"build failed in {project_dir}:\n{result.stdout}\n{result.stderr}")
    candidates = sorted((project_dir / "tests/FarClaim.Scenarios/bin/Release").glob("*/FarClaim.Scenarios.dll"))
    if not candidates:
        raise AssertionError("built scenario runner DLL was not found")
    return candidates[-1]


def run(dll: Path, args: list[str], cwd: Path | None = None,
        extra_env: dict[str, str] | None = None) -> tuple[int, str, str, float]:
    started = time.monotonic()
    env = ENV if extra_env is None else {**ENV, **extra_env}
    result = subprocess.run(
        ["dotnet", str(dll), *args], cwd=cwd or ROOT, env=env,
        capture_output=True, text=True, timeout=120,
    )
    return result.returncode, result.stdout, result.stderr, time.monotonic() - started


def check(condition: bool, reason: str) -> None:
    if not condition:
        raise AssertionError(reason)


def list_rows(dll: Path, *extra: str) -> list[dict[str, str]]:
    rc, out, err, _ = run(dll, ["--list", *extra])
    check(rc == 0, f"--list failed: {err}")
    lines = out.splitlines()
    check(lines[0] == "ID\tNAME\tTAGS\tFIXTURES\tEXECUTION", "unexpected --list header")
    rows = []
    for line in lines[1:]:
        if line.startswith(("1 scenario", "2 scenario", "3 scenario")) or "scenario(s) listed" in line or line.startswith("Required fixtures:"):
            continue
        parts = line.split("\t")
        if len(parts) != 5:
            raise AssertionError(f"bad --list row: {line!r}")
        rows.append(dict(zip(["id", "name", "tags", "fixtures", "execution"], parts)))
    return rows


def main() -> int:
    checks = 0
    with tempfile.TemporaryDirectory(prefix="farclaim-runner-tests-") as temp_name:
        temp = Path(temp_name)
        dll = build(ROOT)
        rows = list_rows(dll)
        check(len(rows) >= 166, f"expected at least 166 default scenarios, found {len(rows)}")
        ids = [row["id"] for row in rows]
        check(len(ids) == len(set(ids)), "scenario IDs are not unique")
        check(all(row["fixtures"] for row in rows), "fixture metadata missing")
        check(any(row["execution"] == "exclusive" for row in rows), "data mods fixture was not marked exclusive")
        checks += 1

        data_mod = next(row for row in rows if "data-mods-validate" in row["id"])
        check("exclusive" in data_mod["tags"], "exclusive scenario lacks exclusive tag")
        selected = list_rows(dll, "--tag", "data-mod")
        check([row["id"] for row in selected] == [data_mod["id"]], "--tag data-mod did not select the data mod scenario")
        excluded = list_rows(dll, "--exclude-tag", "data-mod")
        check(data_mod["id"] not in [row["id"] for row in excluded], "--exclude-tag did not remove the data mod scenario")
        checks += 1

        rc, out, err, _ = run(dll, ["--dry-run", "--only", "precision assay", "--workers", "4"])
        check(rc == 0, f"--dry-run failed: {err}")
        check("Dry run:" in out and "PLAN " in out and "precision-assay-and-mass-balance" in out, "dry run plan missing selected scenario")
        check("PASS " not in out, "dry run executed a scenario")
        checks += 1

        for bad_args, needle in [
            (["--only", "no-such-scenario-zzz"], "matched no scenarios"),
            (["--id", "no-such-id-zzz"], "Unknown scenario ID"),
            (["--id", data_mod["id"], "--exclude", "data mods"], "Selection matched no scenarios"),
            (["--workers", "0"], "workers expects"),
            (["--unknown-option"], "Unknown scenario option"),
            (["--id", data_mod["id"], "--timing-report", str(temp / "x.json"), "--list"], "cannot be combined"),
        ]:
            rc, out, err, _ = run(dll, bad_args)
            check(rc == 1 and needle.lower() in (out + err).lower(), f"bad selection {bad_args} was not rejected: rc={rc} {out} {err}")
        checks += 1

        report_path = temp / "serial.json"
        rc, out, err, wall = run(dll, ["--only", "precision assay", "--workers", "1", "--timing-report", str(report_path)])
        check(rc == 0, f"single serial run failed: {err}")
        report = json.loads(report_path.read_text())
        check(report["schemaVersion"] == 1 and report["complete"] is True, "serial report version/completeness wrong")
        check(report["workers"] == 1 and report["selection"]["count"] == 1, "serial report worker count wrong")
        entry = report["scenarios"][0]
        check(entry["id"] == "precision-assay-and-mass-balance" and entry["outcome"] == "passed", "serial report scenario entry wrong")
        check(all(entry.get(field) is not None for field in ["durationMs", "startedMs", "endedMs", "worker"]), "serial report timings missing")
        check(all(field in report["timing"] for field in ["selectionMs", "executionMs", "finalizeMs", "scenarioSumMs", "scenarioMaxMs"]), "phase timings missing")
        check("Slowest 1:" in out, "slow test summary missing")
        checks += 1

        # Exercise parallel scheduling and check the exclusive scenario never overlaps another scenario.
        before_exclusive = next(row for row in rows if row["id"] == "flight-outcome-signals")
        after_exclusive = next(row for row in rows if row["id"].startswith("opening-award-funds"))
        parallel_args = ["--id", f"{before_exclusive['id']},{data_mod['id']},{after_exclusive['id']}",
                         "--workers", "4", "--timing-report", str(temp / "parallel.json")]
        rc, out, err, _ = run(dll, parallel_args)
        check(rc == 0, f"parallel exclusive run failed: {out} {err}")
        parallel = json.loads((temp / "parallel.json").read_text())
        exclusive_entry = next(item for item in parallel["scenarios"] if item["id"] == data_mod["id"])
        before_entry = next(item for item in parallel["scenarios"] if item["id"] == before_exclusive["id"])
        after_entry = next(item for item in parallel["scenarios"] if item["id"] == after_exclusive["id"])
        check(exclusive_entry["outcome"] == "passed" and before_entry["outcome"] == "passed" and after_entry["outcome"] == "passed",
              "parallel outcomes wrong")
        check(before_entry["endedMs"] <= exclusive_entry["startedMs"] + 0.01 and
              after_entry["endedMs"] <= exclusive_entry["startedMs"] + 0.01,
              f"normal scenario overlapped exclusive: normals end {before_entry['endedMs']}/{after_entry['endedMs']}, exclusive starts {exclusive_entry['startedMs']}")
        check(parallel["requestedWorkers"] == "4" and parallel["workers"] == 3 and parallel["complete"] is True,
              "parallel report settings wrong")
        checks += 1

        # Disposable copy: inject a known failure, confirm report/exit code, rerun by ID, restore and rerun.
        copy = temp / "disposable"
        shutil.copytree(ROOT, copy, ignore=IGNORE)
        presentation = copy / "tests/FarClaim.Scenarios/PresentationScenarios.cs"
        original_source = presentation.read_text()
        presentation.write_text(original_source.replace(
            "    public static void Run()\n    {\n",
            "    public static void Run()\n    {\n        if (Environment.GetEnvironmentVariable(\"FARCLAIM_RUNNER_TEST_FAIL\") == \"1\") throw new InvalidOperationException(\"intentional known failure\");\n",
            1,
        ))
        copy_dll = build(copy)
        fail_env = {"FARCLAIM_RUNNER_TEST_FAIL": "1"}
        fail_report = temp / "fail.json"
        rc, out, err, _ = run(copy_dll, ["--id", "flight-outcome-signals", "--timing-report", str(fail_report)], cwd=copy, extra_env=fail_env)
        check(rc == 1, f"known failure did not exit 1: rc={rc} {out} {err}")
        check("0/1 scenarios passed." in out and "FAIL flight outcome signals" in err, "known failure output missing")
        failed = json.loads(fail_report.read_text())
        check(failed["complete"] is True and failed["scenarios"][0]["outcome"] == "failed", "failed report did not mark failure")
        check("intentional known failure" in (failed["scenarios"][0]["error"] or ""), "failure message missing from report")
        checks += 1

        rc, out, err, _ = run(copy_dll, ["--rerun-failed", str(fail_report), "--timing-report", str(temp / "rerun-fail.json")], cwd=copy, extra_env=fail_env)
        check(rc == 1, "rerun of failed ID did not still fail")
        rerun = json.loads((temp / "rerun-fail.json").read_text())
        check(rerun["selection"]["rerunOf"] == str(fail_report) and rerun["scenarios"][0]["id"] == "flight-outcome-signals", "rerun failed selection wrong")
        check(rerun["selection"]["stale"] is False, "unchanged catalog was flagged stale")
        checks += 1

        for exclude_args in (["--exclude", "flight outcome signals"], ["--exclude-tag", "presentation"]):
            rc, out, err, _ = run(copy_dll, ["--rerun-failed", str(fail_report), *exclude_args], cwd=copy, extra_env=fail_env)
            check(rc == 1 and "Selection matched no scenarios" in err, f"rerun exclusion {exclude_args} was not applied")
        rc, out, err, _ = run(copy_dll, ["--rerun-failed", str(fail_report), "--exclude-tag", "program",
                                          "--timing-report", str(temp / "rerun-filtered.json")], cwd=copy, extra_env=fail_env)
        filtered = json.loads((temp / "rerun-filtered.json").read_text())
        check(rc == 1 and filtered["selection"]["count"] == 1 and filtered["scenarios"][0]["id"] == "flight-outcome-signals",
              "rerun exclusion removed an unrelated scenario")
        checks += 1

        stale_data = json.loads(fail_report.read_text())
        stale_data["catalogFingerprint"] = "0" * 64
        stale_path = temp / "stale.json"
        stale_path.write_text(json.dumps(stale_data))
        rc, out, err, _ = run(copy_dll, ["--rerun-failed", str(stale_path), "--timing-report", str(temp / "stale-rerun.json")], cwd=copy, extra_env=fail_env)
        stale_rerun = json.loads((temp / "stale-rerun.json").read_text())
        check(rc == 1 and "STALE selection:" in err and stale_rerun["selection"]["stale"] is True, "stale report was not flagged")
        unknown = json.loads(fail_report.read_text())
        unknown["scenarios"][0]["id"] = "missing-scenario-id"
        unknown_path = temp / "unknown.json"
        unknown_path.write_text(json.dumps(unknown))
        rc, out, err, _ = run(copy_dll, ["--rerun-failed", str(unknown_path)], cwd=copy, extra_env=fail_env)
        check(rc == 1 and "Stale selection" in err, "unknown failed ID was not rejected as stale")
        checks += 1

        presentation.write_text(original_source)
        copy_dll = build(copy)
        rc, out, err, _ = run(copy_dll, ["--rerun-failed", str(fail_report), "--timing-report", str(temp / "fixed.json")], cwd=copy)
        fixed = json.loads((temp / "fixed.json").read_text())
        check(rc == 0 and fixed["complete"] is True and fixed["scenarios"][0]["outcome"] == "passed", "rerun after removing known failure did not pass")
        checks += 1

        # Default selection must still cover every listed case; serial dry-run keeps catalog order.
        default_plan_rc, default_plan, default_err, _ = run(dll, ["--dry-run"])
        check(default_plan_rc == 0, f"full dry run failed: {default_err}")
        planned_ids = [line.split(" id=")[1].split(" ")[0] for line in default_plan.splitlines() if line.startswith("PLAN ")]
        check(len(planned_ids) == len(ids) and set(planned_ids) == set(ids), "default selection does not cover every listed scenario")
        serial_plan_rc, serial_plan, serial_err, _ = run(dll, ["--dry-run", "--workers", "1"])
        check(serial_plan_rc == 0, f"serial dry run failed: {serial_err}")
        serial_ids = [line.split(" id=")[1].split(" ")[0] for line in serial_plan.splitlines() if line.startswith("PLAN ")]
        check(serial_ids == ids, "serial dry run did not preserve catalog order")
        checks += 1

        # SIGINT must stop scheduling, mark the report incomplete and remove the isolated temp root.
        cancel_report = temp / "cancel.json"
        temp_base = Path(tempfile.gettempdir())
        before_runs = set(temp_base.glob("farclaim-run-*"))
        process = subprocess.Popen(
            ["dotnet", str(dll), "--workers", "4", "--timing-report", str(cancel_report)],
            cwd=ROOT, env=ENV, stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True,
        )
        try:
            ready, _, _ = select.select([process.stdout], [], [], 15)
            check(bool(ready), "cancellation run produced no output")
            process.stdout.readline()
            process.send_signal(signal.SIGINT)
            out, err = process.communicate(timeout=30)
        finally:
            if process.poll() is None:
                process.kill()
                process.wait(timeout=5)
        after_runs = set(temp_base.glob("farclaim-run-*"))
        check(process.returncode == 130, f"cancelled run exit code was {process.returncode}")
        check(cancel_report.exists(), "cancelled run wrote no timing report")
        cancelled = json.loads(cancel_report.read_text())
        check(cancelled["complete"] is False and "cancelled" in (cancelled["incompleteReason"] or ""), "cancelled report was not marked incomplete")
        check(any(item["outcome"] == "not-run" for item in cancelled["scenarios"]), "cancelled report has no not-run scenarios")
        check(not (after_runs - before_runs), f"cancelled run left temp state: {after_runs - before_runs}")
        checks += 1

        # Cancellation while the only selected long scenario is active must stay incomplete with exit 130.
        active_report = temp / "cancel-active.json"
        before_runs = set(temp_base.glob("farclaim-run-*"))
        process = subprocess.Popen(
            ["dotnet", str(dll), "--id", "shared-native-load-moves-freight-while-tactical-and-remote-combat-run",
             "--timing-report", str(active_report)],
            cwd=ROOT, env=ENV, stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True,
        )
        try:
            deadline = time.monotonic() + 10
            root_seen = False
            while time.monotonic() < deadline and process.poll() is None:
                if set(temp_base.glob("farclaim-run-*")) - before_runs:
                    root_seen = True
                    break
                time.sleep(0.01)
            check(root_seen and process.poll() is None, "long scenario did not enter execution before cancellation probe")
            time.sleep(0.15)
            process.send_signal(signal.SIGINT)
            out, err = process.communicate(timeout=30)
        finally:
            if process.poll() is None:
                process.kill()
                process.wait(timeout=5)
        check(process.returncode == 130, f"active-scenario cancellation exit code was {process.returncode}")
        active = json.loads(active_report.read_text())
        check(active["complete"] is False and "cancelled" in (active["incompleteReason"] or ""),
              "cancellation during the final active scenario was reported as complete")
        check(all(item["outcome"] == "passed" for item in active["scenarios"]),
              "active scenario did not finish cleanly after cancellation")
        checks += 1

    print(f"{checks} runner regression checks passed.")
    return 0


if __name__ == "__main__":
    try:
        raise SystemExit(main())
    except AssertionError as error:
        print(f"FAIL {error}", file=sys.stderr)
        raise SystemExit(1)
