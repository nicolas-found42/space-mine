#!/usr/bin/env python3
"""Controller for a moderated agent playtest of a Far Claim playtest archive.

The game must run with FAR_CLAIM_VIRTUAL_PAD set to the same folder as PAD_DIR.
Each command holds the controller for its duration, lets the game settle, and
prints the path of a screenshot taken afterwards. The game is paused between commands.

  pad press cross               tap a button (cross circle square triangle l1 r1 l2 r2 l3 r3
                                create options ps up down left right; Xbox names also work)
  pad press cross --times 3     tap it several times
  pad hold cross 1.5            hold a button for 1.5 s
  pad move 0 1 2                push the left stick (x right, y up, -1..1) for 2 s
  pad aim 1 0 0.5               push the right stick
  pad hold l2 3 --move 0 0.6    combine buttons and sticks: hold L2 3 s while pushing the left stick
  pad wait 2                    let 2 s pass with no input
  pad look                      take a screenshot without letting time pass

Add --why "what you expect" to any command to note your intent in the session history.
"""
import argparse
import json
import os
import subprocess
import sys
import time
from pathlib import Path

TRIGGERS = {"l2": "lt", "lt": "lt", "zl": "lt", "r2": "rt", "rt": "rt", "zr": "rt"}


def folder() -> Path:
    path = os.environ.get("PAD_DIR")
    if not path:
        sys.exit("Set PAD_DIR to the controller folder.")
    return Path(path)


def step(buttons, seconds, move=None, aim=None):
    entry = {"ms": round(seconds * 1000), "buttons": []}
    for name in buttons:
        if name.lower() in TRIGGERS:
            entry[TRIGGERS[name.lower()]] = 1.0
        else:
            entry["buttons"].append(name.lower())
    if move:
        entry["left"] = move
    if aim:
        entry["right"] = aim
    return entry


def send(steps, settle_ms=500, timeout=120, why=None):
    pad = folder()
    inbox, outbox = pad / "inbox", pad / "outbox"
    inbox.mkdir(parents=True, exist_ok=True)
    outbox.mkdir(parents=True, exist_ok=True)
    taken = [int(p.stem) for p in list(inbox.glob("*.json")) + list(outbox.glob("*.json")) if p.stem.isdigit()]
    ident = f"{max(taken, default=0) + 1:06d}"
    temporary = inbox / f".{ident}.tmp"
    temporary.write_text(json.dumps({"steps": steps, "settle_ms": settle_ms}))
    temporary.rename(inbox / f"{ident}.json")
    result_path = outbox / f"{ident}.json"
    deadline = time.time() + timeout
    while not result_path.exists():
        if time.time() > deadline:
            sys.exit("The game did not respond. Is it running?")
        time.sleep(0.05)
    result = json.loads(result_path.read_text())
    if "error" in result:
        sys.exit(f"Controller error: {result['error']}")
    shot = Path(result["screenshot"])
    small = shot.with_suffix(".jpg")
    subprocess.run(["sips", "-s", "format", "jpeg", "-Z", "1440", str(shot), "--out", str(small)],
                   check=True, capture_output=True)
    with open(pad / "history.jsonl", "a") as history:
        history.write(json.dumps({"id": ident, "time": time.strftime("%H:%M:%S"), "command": sys.argv[1:],
                                  "why": why, "screen": str(small)}) + "\n")
    print(f"Screen: {small}")


def pair(values):
    return [max(-1.0, min(1.0, float(v))) for v in values] if values else None


def main():
    parser = argparse.ArgumentParser(prog="pad", description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = parser.add_subparsers(dest="verb", required=True)
    note = argparse.ArgumentParser(add_help=False)
    note.add_argument("--why", help="what you are trying to do")
    press = sub.add_parser("press", parents=[note])
    press.add_argument("buttons", nargs="+")
    press.add_argument("--times", type=int, default=1)
    hold = sub.add_parser("hold", parents=[note])
    hold.add_argument("buttons", nargs="*")
    hold.add_argument("seconds", type=float)
    hold.add_argument("--move", nargs=2, metavar=("X", "Y"))
    hold.add_argument("--aim", nargs=2, metavar=("X", "Y"))
    for verb in ("move", "aim"):
        stick = sub.add_parser(verb, parents=[note])
        stick.add_argument("x", type=float)
        stick.add_argument("y", type=float)
        stick.add_argument("seconds", type=float)
    wait = sub.add_parser("wait", parents=[note])
    wait.add_argument("seconds", type=float)
    sub.add_parser("look", parents=[note])
    args = parser.parse_args()
    if args.verb == "press":
        steps = []
        for _ in range(max(1, min(args.times, 20))):
            steps += [step(args.buttons, 0.1), step([], 0.1)]
        send(steps, why=args.why)
    elif args.verb == "hold":
        send([step(args.buttons, args.seconds, pair(args.move), pair(args.aim)), step([], 0.05)], why=args.why)
    elif args.verb in ("move", "aim"):
        values = pair([args.x, args.y])
        send([step([], args.seconds, values if args.verb == "move" else None, values if args.verb == "aim" else None),
              step([], 0.05)], why=args.why)
    elif args.verb == "wait":
        send([], settle_ms=min(10_000, round(args.seconds * 1000)), why=args.why)
    else:
        send([], settle_ms=0, why=args.why)


if __name__ == "__main__":
    main()
