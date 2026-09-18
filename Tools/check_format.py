#!/usr/bin/env python3
"""Whitespace and encoding gate that mirrors .editorconfig without needing Unity or dotnet.

Checks tracked (and new, non-ignored) text files:
  - no tab indentation in .cs, .asmdef, .json, .yml, .yaml, .py files
  - no trailing whitespace (Markdown is exempt, a double space can be a line break)
  - file ends with exactly one newline
  - valid UTF-8 without a BOM

Exit code 0 when clean, 1 when violations exist. Run from the repository root:
    python Tools/check_format.py
"""
import os
import subprocess
import sys

CHECKED = (".cs", ".asmdef", ".json", ".yml", ".yaml", ".py", ".md")
NO_TAB = (".cs", ".asmdef", ".json", ".yml", ".yaml", ".py")
SKIP_PREFIXES = ("Library/", "Temp/", "Logs/", "UserSettings/", "ProjectSettings/", "Packages/packages-lock.json")


def list_files():
    out = subprocess.run(
        ["git", "ls-files", "-c", "-o", "--exclude-standard"],
        check=True, capture_output=True, text=True,
    ).stdout.splitlines()
    # A tracked file may be deleted in the working tree, so skip anything missing on disk.
    return [f for f in out if f.endswith(CHECKED) and not f.startswith(SKIP_PREFIXES) and os.path.exists(f)]


def check(path):
    problems = []
    with open(path, "rb") as fh:
        raw = fh.read()
    if raw.startswith(b"\xef\xbb\xbf"):
        problems.append("has a UTF-8 BOM")
    try:
        text = raw.decode("utf-8")
    except UnicodeDecodeError:
        return [f"{path}: not valid UTF-8"]
    if not text:
        return problems
    if not text.endswith("\n"):
        problems.append("missing final newline")
    elif text.endswith("\n\n") and path.endswith((".cs", ".asmdef", ".json", ".py")):
        problems.append("more than one trailing newline")
    lines = text.replace("\r\n", "\n").split("\n")
    for i, line in enumerate(lines, 1):
        if path.endswith(NO_TAB) and line.startswith("\t"):
            problems.append(f"line {i}: tab indentation")
        if not path.endswith(".md") and line != line.rstrip():
            problems.append(f"line {i}: trailing whitespace")
    return [f"{path}: {p}" for p in problems]


def main():
    violations = []
    files = list_files()
    for f in files:
        violations.extend(check(f))
    if violations:
        print("Format check FAILED:")
        for v in violations:
            print("  " + v)
        return 1
    print(f"Format check passed ({len(files)} files).")
    return 0


if __name__ == "__main__":
    sys.exit(main())
