#!/usr/bin/env python3
"""Clipper98 autonomous orchestrator (pack v2 Phase 4).

For every enabled profile in accounts/profiles.json (or one --account):
  1. python auto_research.py --account <alias>          (research + manifest)
  2. Clipper98.exe --headless --manifest <job.py> --account <alias> --auto-upload
and prints a per-channel summary (rendered files, uploaded URLs, errors).

  python run_autonomous.py [--account <alias>] [--exe <Clipper98.exe>] [--dry-run] [--no-upload] [--skip-research]
"""
from __future__ import annotations

import argparse
import json
import os
import re
import subprocess
import sys
from pathlib import Path

SCRIPT_DIR = Path(__file__).resolve().parent


def find_profiles_path(args) -> Path:
    if args.accounts_dir:
        return Path(args.accounts_dir).expanduser().resolve() / "profiles.json"
    env_dir = os.environ.get("CLIPPER98_ACCOUNTS_DIR")
    if env_dir:
        return Path(env_dir).expanduser().resolve() / "profiles.json"
    exe_dir = Path(args.exe).expanduser().resolve().parent if args.exe else None
    candidates = []
    if exe_dir:
        candidates.append(exe_dir / "accounts" / "profiles.json")
    candidates += [
        SCRIPT_DIR / "accounts" / "profiles.json",
        SCRIPT_DIR.parent / "release-cli" / "accounts" / "profiles.json",
        SCRIPT_DIR / "artifacts" / "publish" / "accounts" / "profiles.json",
    ]
    for candidate in candidates:
        if candidate.is_file():
            return candidate
    return candidates[0]


def find_exe(args) -> Path | None:
    if args.exe:
        path = Path(args.exe).expanduser().resolve()
        return path if path.is_file() else None
    for candidate in (
        SCRIPT_DIR / "artifacts" / "publish" / "Clipper98.exe",
        SCRIPT_DIR.parent / "release-cli" / "Clipper98.exe",
        SCRIPT_DIR / "bin" / "Release" / "net10.0-windows" / "Clipper98.exe",
    ):
        if candidate.is_file():
            return candidate
    return None


def run_command(cmd: list[str], cwd: Path) -> tuple[int, str]:
    print("$ " + " ".join(f'"{c}"' if " " in c else c for c in cmd), flush=True)
    result = subprocess.run(cmd, cwd=str(cwd), capture_output=True, text=True,
                            encoding="utf-8", errors="ignore", timeout=14400)
    output = (result.stdout or "") + (result.stderr or "")
    if output.strip():
        print(output.rstrip(), flush=True)
    return result.returncode, output


def latest_manifest(alias: str, date_stamp: str | None) -> Path | None:
    exact = SCRIPT_DIR / "jobs" / f"job_{alias}_{date_stamp}.py" if date_stamp else None
    if exact and exact.is_file():
        return exact
    folder = SCRIPT_DIR / "jobs"
    matches = sorted(folder.glob(f"job_{alias}_*.py")) if folder.is_dir() else []
    return matches[-1] if matches else None


def main(argv=None) -> int:
    parser = argparse.ArgumentParser(description="Clipper98 autonomous run: research -> render -> upload per account profile.")
    parser.add_argument("--account", "--alias", dest="account", default=None, help="only this profile alias")
    parser.add_argument("--accounts-dir", default=None, help="folder containing profiles.json")
    parser.add_argument("--exe", default=None, help="path to Clipper98.exe")
    parser.add_argument("--date", default=None, help="manifest date YYYY-MM-DD (default: today)")
    parser.add_argument("--dry-run", action="store_true", help="research dry-run + print planned commands; no render/upload")
    parser.add_argument("--no-upload", action="store_true", help="render only, do not pass --auto-upload")
    parser.add_argument("--skip-research", action="store_true", help="reuse the newest jobs/job_<alias>_*.py manifest")
    parser.add_argument("--source-url", default=None, help="single source URL forwarded to auto_research (ringkas flow)")
    args = parser.parse_args(argv)

    profiles_path = find_profiles_path(args)
    if not profiles_path.is_file():
        print(f"error: profiles.json not found at {profiles_path}\n"
              "Add an account first: Clipper98.exe --add-account --market <US|ID|custom>", file=sys.stderr)
        return 1
    data = json.loads(profiles_path.read_text(encoding="utf-8-sig"))
    if isinstance(data, dict):
        data = data.get("profiles", [])
    profiles = [p for p in data if p.get("enabled", True)
                and (not args.account or str(p.get("alias", "")).lower() == args.account.lower())]
    if not profiles:
        print(f"error: no enabled profile matching {'--account ' + args.account if args.account else 'any alias'} in {profiles_path}", file=sys.stderr)
        return 1

    exe = find_exe(args)
    if exe is None and not args.dry_run:
        print("error: Clipper98.exe not found. Pass --exe <path> or publish first (scripts\\Build-Clipper98.ps1).", file=sys.stderr)
        return 1

    python = sys.executable
    research = SCRIPT_DIR / "auto_research.py"
    summaries: list[dict] = []
    overall_ok = True

    for profile in profiles:
        alias = str(profile.get("alias") or "?")
        market = str(profile.get("target_market") or "custom")
        channel = str(profile.get("channel_title") or "")
        print(f"\n=== [{alias}] {channel} [{market}] ===", flush=True)
        entry: dict = {"alias": alias, "channel": channel, "market": market,
                       "manifest": "", "rendered": [], "uploaded": [], "errors": []}
        summaries.append(entry)

        manifest: Path | None = None
        if args.skip_research:
            manifest = latest_manifest(alias, args.date)
            if manifest is None:
                entry["errors"].append(f"no existing jobs/job_{alias}_*.py manifest found")
                overall_ok = False
                continue
            print(f"Reusing manifest: {manifest}")
        else:
            cmd = [python, str(research), "--account", alias]
            if args.exe:
                cmd += ["--exe", str(exe)]
            if args.accounts_dir:
                cmd += ["--accounts-dir", args.accounts_dir]
            if args.date:
                cmd += ["--date", args.date]
            if args.source_url:
                cmd += ["--source-url", args.source_url]
            if args.dry_run:
                cmd += ["--dry-run"]
            code, output = run_command(cmd, SCRIPT_DIR)
            match = re.search(r"^MANIFEST=(.+)$", output, flags=re.MULTILINE)
            if match:
                manifest = Path(match.group(1).strip())
            if code != 0:
                entry["errors"].append(f"auto_research exited {code}")
                overall_ok = False
                continue
            if args.dry_run:
                entry["manifest"] = str(manifest or "(dry-run)")
                continue

        if manifest is None or not manifest.is_file():
            entry["errors"].append("research did not produce a manifest file")
            overall_ok = False
            continue
        entry["manifest"] = str(manifest)

        headless_cmd = [str(exe), "--headless", "--manifest", str(manifest), "--account", alias]
        if not args.no_upload:
            headless_cmd.append("--auto-upload")
        if args.dry_run:
            print("DRY RUN command: " + " ".join(headless_cmd))
            continue
        code, output = run_command(headless_cmd, SCRIPT_DIR)
        entry["rendered"] = re.findall(r"^OUTPUT:\s*(.+)$", output, flags=re.MULTILINE)
        entry["uploaded"] = sorted(set(re.findall(r"https://youtu\.be/[A-Za-z0-9_-]{6,}", output)))
        if code != 0:
            entry["errors"].append(f"headless render/upload exited {code}")
            overall_ok = False

    print("\n================ SUMMARY ================")
    for entry in summaries:
        status = "OK" if not entry["errors"] else "FAILED"
        print(f"[{status}] {entry['alias']} ({entry['channel']}) [{entry['market']}]")
        if entry["manifest"]:
            print(f"  manifest : {entry['manifest']}")
        for rendered in entry["rendered"]:
            print(f"  rendered : {rendered}")
        for url in entry["uploaded"]:
            print(f"  uploaded : {url}")
        for error in entry["errors"]:
            print(f"  error    : {error}")
    return 0 if overall_ok else 1


if __name__ == "__main__":
    raise SystemExit(main())
