#!/usr/bin/env python3
"""Checks that docs/evidence/ has a passing record for every release requirement: python3 tools/check-evidence.py [--commit REF].

A requirement is <check>@<OS>, optionally :packaged (the check used an installed build) or :native (not WSL). A record counts for
the release commit when it names that commit, or an ancestor whose difference to it lies only in docs/evidence/, the evidence
tools, Markdown files and the generated website pages (committing a record makes a new commit). Records made with uncommitted changes never count. When a requirement has several records, the latest
decides, so a later failure is not hidden by an earlier pass. Exits 1 when a requirement is missing or failed.
"""
from __future__ import annotations

import argparse
import json
import subprocess
import sys
import xml.etree.ElementTree as ET
from dataclasses import dataclass
from datetime import datetime
from functools import cache
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
EVIDENCE = ROOT / "docs" / "evidence"
# Paths that never reach a build or a test: the records, the tools that write and check them, Markdown (no project or
# test reads a .md file; release notes come from CHANGELOG.md at packaging time, after the tests) and the website pages
# generated from it (tools/build-docs.py, tools/generate-changelog.py).
EVIDENCE_ONLY = ("docs/evidence/", "tools/record-evidence.", "tools/check-evidence.py", "docs/sitemap.xml")


def doc_only(path: str) -> bool:
    website_page = path.startswith("docs/") and path.count("/") == 1 and path.endswith(".html")
    return path.startswith(EVIDENCE_ONLY) or path.endswith(".md") or website_page

# The release checklist (docs/release-checklist.md) lists the same requirements with what each check covers.
TESTS = ["tests@macOS", "tests@Windows", "tests@Linux"]
# 1.0 ships without code signing (REL-02), so gatekeeper@macOS:packaged is not required; pass it with --require once
# the macOS build is signed and notarized.
RELEASE = TESTS + [
    "packaged-flow@macOS:packaged", "packaged-flow@Windows:packaged", "packaged-flow@Linux:packaged",
    "install-upgrade@macOS:packaged", "install-upgrade@Windows:packaged", "install-upgrade@Linux:packaged",
    "keyring@macOS:native", "keyring@Windows:native", "keyring@Linux:native",
]
SCREEN_READERS = ["screen-reader@macOS", "screen-reader@Windows", "screen-reader@Linux"]


def release_requirements(target: str) -> list[str]:
    # Read the target revision so --commit works across release branches.
    props = ET.fromstring(git("show", f"{target}:Directory.Build.props"))
    if props.findtext(".//Version") == "1.0.0-rc.2":
        return RELEASE
    return RELEASE + SCREEN_READERS


@dataclass(frozen=True)
class Requirement:
    check: str
    family: str
    packaged: bool
    native: bool

    @staticmethod
    def parse(text: str) -> Requirement:
        head, *flags = text.split(":")
        check, family = head.split("@")
        return Requirement(check, family, "packaged" in flags, "native" in flags or "packaged" in flags)

    def __str__(self) -> str:
        return f"{self.check}@{self.family}" + (":packaged" if self.packaged else ":native" if self.native else "")


def git(*args: str) -> str:
    return subprocess.run(["git", *args], cwd=ROOT, check=True, capture_output=True, text=True).stdout.strip()


@cache
def counts_for(commit: str, target: str) -> bool:
    """Whether a record of `commit` stands for `target`: the same code, differing at most in docs/evidence/."""
    if commit == target:
        return True
    try:
        if subprocess.run(["git", "merge-base", "--is-ancestor", commit, target], check=False, cwd=ROOT).returncode != 0:
            return False
        changed = [p for p in git("diff", "--name-only", commit, target).splitlines() if p]
    except subprocess.CalledProcessError:
        return False
    return all(doc_only(p) for p in changed)


def records() -> list[dict]:
    found = []
    for path in sorted(EVIDENCE.rglob("*.json")):
        if path.name == "schema.json":
            continue
        try:
            data = json.loads(path.read_text(encoding="utf-8"))
        except (json.JSONDecodeError, UnicodeDecodeError):
            continue
        if isinstance(data, dict) and data.get("schema") == 1:
            data["_path"] = path.relative_to(ROOT).as_posix()
            try:
                # "Latest decides" compares these, so a time that is not ISO 8601 UTC would sort wrongly.
                data["_at"] = datetime.strptime(data.get("recordedAt", ""), "%Y-%m-%dT%H:%M:%SZ")
            except ValueError:
                print(f"  ignored {data['_path']}: recordedAt {data.get('recordedAt')!r} is not yyyy-MM-ddTHH:mm:ssZ", file=sys.stderr)
                continue
            found.append(data)
    return found


def satisfies(record: dict, requirement: Requirement, target: str) -> bool:
    return (record.get("check") == requirement.check and record.get("os", {}).get("family") == requirement.family
            and not record.get("dirty", False) and counts_for(record.get("commit", ""), target)
            and (not requirement.packaged or record.get("packaged") is True)
            and (not requirement.native or record.get("environment") != "wsl"))


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--commit", default="HEAD", help="the release commit (default HEAD)")
    parser.add_argument("--only-tests", action="store_true", help="require only the automated test records")
    parser.add_argument("--require", action="append", default=[], help="an extra requirement such as gatekeeper@macOS:packaged")
    args = parser.parse_args()

    target = git("rev-parse", args.commit)
    requirements = [Requirement.parse(r) for r in (TESTS if args.only_tests else release_requirements(target)) + args.require]
    all_records = records()
    missing = 0
    print(f"Evidence for {target[:12]} ({len(all_records)} records in docs/evidence):")
    for requirement in requirements:
        matches = sorted((r for r in all_records if satisfies(r, requirement, target)), key=lambda r: r["_at"])
        if not matches:
            print(f"  MISSING {requirement}")
            missing += 1
            continue
        latest = matches[-1]
        ok = latest.get("result") == "passed"
        counts = latest.get("counts") or {}
        detail = f"{counts.get('passed')}/{counts.get('total')} passed" if counts else latest.get("notes", "")[:60]
        print(f"  {'ok' if ok else 'FAILED':7} {requirement}  {latest['_path']}  {latest.get('recordedBy', '')}  {detail}")
        missing += 0 if ok else 1
    print("All release evidence is present." if missing == 0 else f"{missing} requirement(s) missing or failed.")
    return 0 if missing == 0 else 1


if __name__ == "__main__":
    sys.exit(main())
