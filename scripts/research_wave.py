"""Validate a child tool check and reconcile scout evidence with the checkout and Jev receipts.

No network or credentials. The research agent uses its own MCP connections. Reports and
verification responses stay in the caller's wave directory, outside the repository.
"""
import argparse
import hashlib
import json
import subprocess
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
PROBE = "Far Claim uses the seed 41702 in the example."


def accepted(result, claim):
    return (result.get("claim") == claim and result.get("verdict") == "verified"
            and result.get("action") == "auto")


def preflight(receipt, target):
    if receipt["target"] != target or not all(value.strip() for value in target.values()):
        raise ValueError("Child provider, model or reasoning differs from the requested target")
    for tool in ("keenable", "tinyfish"):
        if not all(fragment in receipt[tool] for fragment in ("example.org", "documentation purposes")):
            raise ValueError(f"Missing IANA excerpt from {tool}")
    if not accepted(receipt["jev"], PROBE):
        raise ValueError("Jev did not verify the seed probe")


def local_excerpt(source):
    name, span = source.rsplit(":", 1)
    path = (ROOT / name).resolve()
    path.relative_to(ROOT)
    start, end = map(int, span.split("-"))
    lines = path.read_text().splitlines()
    if not 1 <= start <= end <= len(lines):
        raise ValueError(f"Invalid source range {source}")
    return "\n".join(lines[start - 1:end])


def reconcile(folder):
    ledger = []
    revision = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=ROOT, text=True).strip()
    for report in sorted(folder.glob("scout-*.json")):
        for item in json.loads(report.read_text()):
            source, excerpt, claim, inference = (item[key] for key in ("source", "excerpt", "claim", "inference"))
            if not all(isinstance(value, str) and value.strip() for value in (source, excerpt, claim)):
                raise ValueError(f"{report}: missing evidence")
            if not isinstance(inference, str):
                raise ValueError(f"{report}: separate the inference from the observed claim")
            # Bind each receipt to one claim and its exact evidence. A changed claim or
            # excerpt gets a fresh request. Multiple scouts can share the same receipt.
            request = {"claims": [claim], "evidence": excerpt}
            payload = json.dumps(request, sort_keys=True)
            key = hashlib.sha256(payload.encode()).hexdigest()
            result = folder / f"result-{key}.json"
            status = "pending"
            if not source.startswith("https://") and excerpt not in local_excerpt(source):
                status = "stale"
            elif result.exists():
                answer = json.loads(result.read_text())
                if answer["tool"] != "jev_verify" or len(answer["results"]) != 1:
                    raise ValueError(f"Wrong verification response in {result}")
                verdict = answer["results"][0]
                if verdict["claim"] != claim:
                    raise ValueError(f"Claim mismatch in {result}")
                status = "verified" if accepted(verdict, claim) else verdict["verdict"] + "-review"
            ledger.append(dict(report=report.name, source=source, claim=claim, inference=inference,
                               status=status, key=key, excerpt=excerpt))
    if not ledger:
        raise ValueError("No scout evidence found")
    pending = {row["key"]: {"claims": [row["claim"]], "evidence": row["excerpt"]}
               for row in ledger if row["status"] == "pending"}
    (folder / "pending.json").write_text(json.dumps(pending, indent=2) + "\n")
    (folder / "ledger.json").write_text(json.dumps({"revision": revision, "entries": ledger}, indent=2) + "\n")
    unresolved = sum(row["status"] != "verified" for row in ledger)
    print(f"{len(ledger)} observations, {len(pending)} Jev requests, {unresolved} unresolved.")
    return unresolved


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    commands = parser.add_subparsers(dest="action", required=True)
    probe = commands.add_parser("preflight")
    probe.add_argument("receipt", type=Path)
    for field in ("provider", "model", "reasoning"):
        probe.add_argument("--" + field, required=True)
    commands.add_parser("reconcile").add_argument("folder", type=Path)
    args = parser.parse_args()
    if args.action == "preflight":
        preflight(json.loads(args.receipt.read_text()), dict(provider=args.provider, model=args.model,
                                                           reasoning=args.reasoning))
        print("Provider, model, reasoning, retrieval and verification receipts match.")
    elif reconcile(args.folder):
        raise SystemExit(1)
