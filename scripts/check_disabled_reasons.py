#!/usr/bin/env python3
"""Fail when a desktop Button/Control/TabButton call can be disabled without a reason.

The scan is a lightweight source audit: it finds positional or named `enabled`
arguments that are not the literal `true`, and flags any call that does not
supply a `disabledReason` named argument. It is intentionally conservative and
skips calls whose enabled expression cannot be identified.
"""

from __future__ import annotations

import pathlib
import re
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent / "src" / "FarClaim.Desktop"
CALL = re.compile(r"(?<![\w.])(Button|Control|TabButton)\s*\(")
NAMED = re.compile(r"^[A-Za-z_]\w*\s*:")


def split_args(source: str) -> list[str]:
    args: list[str] = []
    depth = 0
    current: list[str] = []
    in_string = False
    escape = False
    for char in source:
        if in_string:
            current.append(char)
            if escape:
                escape = False
            elif char == "\\":
                escape = True
            elif char == '"':
                in_string = False
            continue
        if char == '"':
            in_string = True
            current.append(char)
        elif char in "([{":
            depth += 1
            current.append(char)
        elif char in ")]}":
            depth -= 1
            current.append(char)
        elif char == "," and depth == 0:
            args.append("".join(current).strip())
            current = []
        else:
            current.append(char)
    if "".join(current).strip():
        args.append("".join(current).strip())
    return args


def call_text(source: str, start: int) -> str:
    depth = 1
    in_string = False
    escape = False
    index = start
    while index < len(source) and depth:
        char = source[index]
        if in_string:
            if escape:
                escape = False
            elif char == "\\":
                escape = True
            elif char == '"':
                in_string = False
        elif char == '"':
            in_string = True
        elif char == "(":
            depth += 1
        elif char == ")":
            depth -= 1
        index += 1
    return source[start:index - 1]


def enabled_expression(args: list[str], call: str) -> str | None:
    positional: list[str] = []
    for arg in args:
        if NAMED.match(arg):
            break
        positional.append(arg)
    if len(positional) >= 4:
        return positional[3].strip()
    match = re.search(r"\benabled\s*:\s*([^,]+)", call)
    return match.group(1).strip() if match else None


def main() -> int:
    found = 0
    for path in sorted(ROOT.glob("*.cs")):
        source = path.read_text()
        for match in CALL.finditer(source):
            call = call_text(source, match.end())
            if "disabledReason" in call:
                continue
            enabled = enabled_expression(split_args(call), call)
            if enabled is None or enabled == "true":
                continue
            line = source.count("\n", 0, match.start()) + 1
            print(f"{path.name}:{line}: {match.group(1)} enabled={enabled}")
            found += 1
    print(f"disabledReason sweep: {found} call(s) without a reason")
    return 1 if found else 0


if __name__ == "__main__":
    sys.exit(main())
