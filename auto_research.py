#!/usr/bin/env python3
"""Clipper98 autonomous research (pack v2 Phase 3).

Reads one account profile from accounts/profiles.json, loads that profile's
SKILL.md as the Gemini system instruction, gathers recent source videos with
yt-dlp, filters them against the profile's blacklist spreadsheet tab, transcribes
audio locally with Whisper (never YouTube captions), asks Gemini to curate a
CLIPPER_JOB manifest, validates it, and saves job_<alias>_<date>.py.

Stdlib only. External tools: yt-dlp, ffmpeg, whisper-cli (+ model) next to the
Clipper98 exe or on PATH (install with: Clipper98.exe setup).

Examples:
  python auto_research.py --account us_main --dry-run
  python auto_research.py --account id_main
  python auto_research.py --account ringkas_main --source-url https://youtu.be/xxxx --transcript-mode whisper
"""
from __future__ import annotations

import argparse
import ast
import csv
import io
import json
import os
import re
import shutil
import subprocess
import sys
import tempfile
import urllib.parse
import urllib.request
from datetime import date, datetime, timedelta
from pathlib import Path

SCRIPT_DIR = Path(__file__).resolve().parent
ALLOWED_PATTERNS = {"split_screen", "split_screen_2x1"}
VIDEO_ID_RE = re.compile(r"(?:v=|youtu\.be/)([A-Za-z0-9_-]{11})")
RANGE_RE = re.compile(
    r"(\d{1,2}:\d{2}(?::\d{2})?)\s*[-–—]\s*(\d{1,2}:\d{2}(?::\d{2})?)"
)


def log(message: str) -> None:
    print(message, flush=True)


def warn(message: str) -> None:
    print(f"warning: {message}", file=sys.stderr, flush=True)


# --------------------------------------------------------------------------- paths

def load_dotenv() -> None:
    """Populate os.environ from the first .env found (cwd, script dir, exe dir)."""
    candidates = [Path.cwd() / ".env", SCRIPT_DIR / ".env"]
    for candidate in candidates:
        if not candidate.is_file():
            continue
        for raw in candidate.read_text(encoding="utf-8", errors="ignore").splitlines():
            line = raw.strip()
            if not line or line.startswith("#") or "=" not in line:
                continue
            key, _, value = line.partition("=")
            key, value = key.strip(), value.strip().strip('"').strip("'")
            if key:
                os.environ.setdefault(key, value)
        return


def exe_candidates(args) -> list[Path]:
    dirs: list[Path] = []
    if args.exe:
        dirs.append(Path(args.exe).expanduser().resolve().parent)
    dirs += [
        SCRIPT_DIR / "artifacts" / "publish",
        SCRIPT_DIR.parent / "release-cli",
        SCRIPT_DIR / "bin" / "Release" / "net10.0-windows",
        SCRIPT_DIR,
    ]
    return dirs


def find_exe_dir(args) -> Path:
    for directory in exe_candidates(args):
        if (directory / "Clipper98.exe").is_file():
            return directory
    return exe_candidates(args)[0]


def find_profiles_path(args) -> Path:
    if args.accounts_dir:
        return Path(args.accounts_dir).expanduser().resolve() / "profiles.json"
    env_dir = os.environ.get("CLIPPER98_ACCOUNTS_DIR")
    if env_dir:
        return Path(env_dir).expanduser().resolve() / "profiles.json"
    for directory in exe_candidates(args):
        candidate = directory / "accounts" / "profiles.json"
        if candidate.is_file():
            return candidate
    return exe_candidates(args)[0] / "accounts" / "profiles.json"


def load_profiles(args) -> tuple[Path, list[dict]]:
    path = find_profiles_path(args)
    if not path.is_file():
        raise SystemExit(
            f"error: profiles.json not found at {path}\n"
            "Add an account first: Clipper98.exe --add-account --market <US|ID|custom> [--alias <name>]"
        )
    data = json.loads(path.read_text(encoding="utf-8-sig"))
    if isinstance(data, dict):
        data = data.get("profiles", [])
    if not isinstance(data, list):
        raise SystemExit(f"error: {path} does not contain a profile list")
    return path, data


def find_profile(profiles: list[dict], alias: str) -> dict:
    for profile in profiles:
        if str(profile.get("alias", "")).lower() == alias.lower():
            if not profile.get("enabled", True):
                raise SystemExit(f"error: account '{alias}' is disabled in profiles.json")
            return profile
    available = ", ".join(str(p.get("alias", "?")) for p in profiles) or "(none)"
    raise SystemExit(f"error: account '{alias}' not found in profiles.json. Available: {available}")


def read_skill(profile: dict, exe_dir: Path) -> tuple[str, Path]:
    skill_ref = str(profile.get("skill_path") or "").strip()
    if not skill_ref:
        raise SystemExit(f"error: profile '{profile.get('alias')}' has no skill_path in profiles.json")
    candidates: list[Path] = []
    raw = Path(skill_ref)
    if raw.is_absolute():
        candidates.append(raw)
    else:
        candidates += [SCRIPT_DIR / raw, exe_dir / raw, Path.cwd() / raw]
        name = raw.name
        if name == "SKILL.md":
            candidates += [SCRIPT_DIR / "skills" / raw.parent.name / "SKILL.md",
                           exe_dir / "skills" / raw.parent.name / "SKILL.md"]
    for candidate in candidates:
        if candidate.is_file():
            return candidate.read_text(encoding="utf-8-sig"), candidate
    searched = "\n  ".join(str(c) for c in candidates)
    raise SystemExit(f"error: SKILL.md for profile '{profile.get('alias')}' not found. Searched:\n  {searched}")


def find_tool(name: str, exe_dir: Path) -> str | None:
    exe_name = name if name.endswith(".exe") else f"{name}.exe"
    for base in (exe_dir / "tools", SCRIPT_DIR / "tools", SCRIPT_DIR / "bin" / "Release" / "net10.0-windows" / "tools"):
        candidate = base / exe_name
        if candidate.is_file():
            return str(candidate)
    return shutil.which(name)


def find_whisper_model(exe_dir: Path) -> Path | None:
    for base in (exe_dir / "tools" / "models", SCRIPT_DIR / "tools" / "models",
                 SCRIPT_DIR / "bin" / "Release" / "net10.0-windows" / "tools" / "models"):
        candidate = base / "ggml-large-v3-turbo.bin"
        if candidate.is_file():
            return candidate
    return None


# --------------------------------------------------------------------------- subprocess helpers

def run_json_lines(cmd: list[str], timeout: int = 600) -> list[dict]:
    result = subprocess.run(cmd, capture_output=True, text=True, encoding="utf-8", errors="ignore", timeout=timeout)
    if result.returncode != 0:
        tail = (result.stderr or result.stdout or "").strip().splitlines()[-3:]
        raise RuntimeError(f"command failed ({' '.join(cmd[:2])}...): {' | '.join(tail)}")
    rows = []
    for line in result.stdout.splitlines():
        line = line.strip()
        if line.startswith("{"):
            try:
                rows.append(json.loads(line))
            except json.JSONDecodeError:
                pass
    return rows


def dump_video_info(yt_dlp: str, url: str) -> dict:
    cmd = [yt_dlp, "--no-playlist", "--skip-download", "--dump-single-json",
           "--no-write-subs", "--no-write-auto-subs", "--no-warnings", "--no-progress", url]
    result = subprocess.run(cmd, capture_output=True, text=True, encoding="utf-8", errors="ignore", timeout=300)
    if result.returncode != 0:
        tail = (result.stderr or "").strip().splitlines()[-2:]
        raise RuntimeError(f"yt-dlp could not read {url}: {' | '.join(tail)}")
    return json.loads(result.stdout)


def upload_date_of(info: dict) -> date | None:
    stamp = info.get("upload_date") or ""
    if len(stamp) == 8 and stamp.isdigit():
        try:
            return datetime.strptime(stamp, "%Y%m%d").date()
        except ValueError:
            return None
    ts = info.get("timestamp")
    if isinstance(ts, (int, float)) and ts > 0:
        return datetime.fromtimestamp(ts).date()
    return None


# --------------------------------------------------------------------------- blacklist

def parse_timestamp(text: str) -> float | None:
    parts = text.strip().split(":")
    try:
        nums = [float(p) for p in parts]
    except ValueError:
        return None
    if len(nums) == 2:
        return nums[0] * 60 + nums[1]
    if len(nums) == 3:
        return nums[0] * 3600 + nums[1] * 60 + nums[2]
    return None


def extract_blacklist(rows: list[list[str]]) -> tuple[set[str], dict[str, list[tuple[float, float]]]]:
    """Collect used video ids and (video_id -> used ranges) from spreadsheet rows."""
    ids: set[str] = set()
    ranges: dict[str, list[tuple[float, float]]] = {}
    for row in rows:
        cells = [str(c or "") for c in row]
        row_ids = set()
        for cell in cells:
            row_ids.update(VIDEO_ID_RE.findall(cell))
            token = cell.strip()
            if re.fullmatch(r"[A-Za-z0-9_-]{11}", token):
                row_ids.add(token)
        ids.update(row_ids)
        if len(row_ids) == 1:
            video_id = next(iter(row_ids))
            for cell in cells:
                for m in RANGE_RE.finditer(cell):
                    start, end = parse_timestamp(m.group(1)), parse_timestamp(m.group(2))
                    if start is not None and end is not None and end > start:
                        ranges.setdefault(video_id, []).append((start, end))
    return ids, ranges


def load_blacklist(profile: dict, args) -> tuple[set[str], dict[str, list[tuple[float, float]]]]:
    if args.blacklist_csv:
        path = Path(args.blacklist_csv)
        if path.is_file():
            rows = list(csv.reader(io.StringIO(path.read_text(encoding="utf-8-sig", errors="ignore"))))
            return extract_blacklist(rows)
        warn(f"blacklist CSV not found: {path} (continuing without blacklist)")
        return set(), {}

    spreadsheet_id = str(profile.get("spreadsheet_id") or "").strip()
    tab = str(profile.get("blacklist_tab") or "").strip()
    if not spreadsheet_id or not tab:
        warn("profile has no spreadsheet_id/blacklist_tab; continuing without blacklist")
        return set(), {}
    try:
        query = urllib.parse.urlencode({"tqx": "out:json", "sheet": tab})
        url = f"https://docs.google.com/spreadsheets/d/{spreadsheet_id}/gviz/tq?{query}"
        request = urllib.request.Request(url, headers={"User-Agent": "Clipper98-auto-research"})
        with urllib.request.urlopen(request, timeout=30) as response:
            payload = response.read().decode("utf-8", errors="ignore")
        payload = payload[payload.find("{"):payload.rfind("}") + 1]
        table = json.loads(payload).get("table", {})
        rows = []
        for raw_row in table.get("rows", []):
            cells = []
            for cell in raw_row.get("c", []):
                cells.append("" if cell is None else str(cell.get("v", "") if isinstance(cell, dict) else cell))
            rows.append(cells)
        ids, ranges = extract_blacklist(rows)
        log(f"Blacklist tab '{tab}': {len(ids)} used video id(s), {sum(len(v) for v in ranges.values())} used range(s)")
        return ids, ranges
    except Exception as exc:  # non-blocking by design (see skills)
        warn(f"could not read blacklist spreadsheet tab '{tab}' ({exc}); continuing without blacklist")
        return set(), {}


# --------------------------------------------------------------------------- candidates & transcript

def fetch_candidates(profile: dict, config: dict, args, exe_dir: Path) -> list[dict]:
    yt_dlp = find_tool("yt-dlp", exe_dir)
    if not yt_dlp:
        raise SystemExit("error: yt-dlp not found. Run: Clipper98.exe setup")
    market = str(profile.get("target_market") or "custom").upper()
    market = market if market in ("US", "ID") else "RINGKAS"
    section = config.get(market, {}) if isinstance(config.get(market), dict) else {}
    freshness = args.days or int(section.get("freshness_days") or 14)
    cutoff = args.date_obj - timedelta(days=freshness)
    per_channel = args.per_channel or int(section.get("videos_per_channel") or 5)

    sources: list[dict] = []
    if args.source_url:
        sources = [{"name": "provided-url", "url": args.source_url, "single": True}]
    else:
        channels = list(section.get("channels") or [])[: args.max_channels]
        if not channels:
            raise SystemExit(
                f"error: no channels configured for market '{market}' in channels_config.json "
                "(or pass --source-url for the ringkas/custom flow)"
            )
        sources = channels

    seen: set[str] = set()
    candidates: list[dict] = []
    for source in sources:
        name = str(source.get("name") or "channel")
        try:
            if source.get("single"):
                entries = [dump_video_info(yt_dlp, str(source["url"]))]
            elif source.get("search"):
                flat = run_json_lines([yt_dlp, "--flat-playlist", "--dump-json", "--no-warnings",
                                       "--no-progress", f"ytsearch{per_channel}:{source['search']}"])
                entries = []
                for entry in flat:
                    video_id = entry.get("id")
                    if not video_id or video_id in seen:
                        continue
                    seen.add(video_id)
                    entries.append(dump_video_info(yt_dlp, entry.get("webpage_url") or entry.get("url") or video_id))
            else:
                page = str(source["url"]).rstrip("/")
                if not page.endswith("/videos"):
                    page += "/videos"
                flat = run_json_lines([yt_dlp, "--flat-playlist", "--playlist-end", str(per_channel * 2),
                                       "--dump-json", "--no-warnings", "--no-progress", page])
                entries = []
                for entry in flat:
                    video_id = entry.get("id")
                    if not video_id or video_id in seen:
                        continue
                    seen.add(video_id)
                    entries.append(dump_video_info(yt_dlp, entry.get("webpage_url") or entry.get("url") or video_id))
        except Exception as exc:
            warn(f"[{name}] skipped: {exc}")
            continue

        for info in entries:
            video_id = str(info.get("id") or "")
            if not video_id or video_id in seen and not source.get("single"):
                pass
            if not video_id:
                continue
            seen.add(video_id)
            uploaded = upload_date_of(info)
            if uploaded and uploaded < cutoff and not source.get("single"):
                continue
            duration = float(info.get("duration") or 0)
            if duration and duration < 90 and not source.get("single"):
                continue
            candidates.append({
                "id": video_id,
                "url": info.get("webpage_url") or f"https://www.youtube.com/watch?v={video_id}",
                "title": info.get("title") or "",
                "channel": info.get("channel") or info.get("uploader") or name,
                "channel_source": name,
                "duration": duration,
                "upload_date": uploaded.isoformat() if uploaded else "",
                "description": (info.get("description") or "")[:1500],
            })
        log(f"[{name}] partner candidates collected")

    candidates.sort(key=lambda c: c.get("upload_date") or "", reverse=True)
    return candidates[: args.max_videos] if not args.source_url else candidates[:1]


def transcribe_whisper(video_url: str, language: str, work: Path, exe_dir: Path, video_id: str) -> list[dict]:
    """Download audio only with yt-dlp and transcribe locally with whisper-cli. Never downloads YouTube captions."""
    yt_dlp = find_tool("yt-dlp", exe_dir)
    ffmpeg = find_tool("ffmpeg", exe_dir)
    whisper = find_tool("whisper-cli", exe_dir)
    model = find_whisper_model(exe_dir)
    missing = [n for n, v in (("yt-dlp", yt_dlp), ("ffmpeg", ffmpeg), ("whisper-cli", whisper), ("Whisper model", model)) if not v]
    if missing:
        raise SystemExit(f"error: missing {', '.join(missing)} for local transcription. Run: Clipper98.exe setup")

    audio_dir = work / video_id
    audio_dir.mkdir(parents=True, exist_ok=True)
    download_cmd = [yt_dlp, "--no-playlist", "-x", "--audio-format", "wav", "--audio-quality", "5",
                    "--no-write-subs", "--no-write-auto-subs", "--no-warnings", "--no-progress",
                    "-o", str(audio_dir / "audio.%(ext)s"), video_url]
    result = subprocess.run(download_cmd, capture_output=True, text=True, encoding="utf-8", errors="ignore", timeout=1800)
    wavs = sorted(audio_dir.glob("audio*.wav"))
    if result.returncode != 0 or not wavs:
        tail = (result.stderr or "").strip().splitlines()[-2:]
        raise RuntimeError(f"audio download failed for {video_id}: {' | '.join(tail)}")
    wav16 = audio_dir / "audio16.wav"
    conv = subprocess.run([ffmpeg, "-y", "-v", "error", "-i", str(wavs[0]), "-vn", "-ac", "1", "-ar", "16000", str(wav16)],
                          capture_output=True, text=True, timeout=600)
    if conv.returncode != 0 or not wav16.is_file():
        raise RuntimeError(f"ffmpeg audio conversion failed for {video_id}")

    prefix = audio_dir / "transcript"
    proc = subprocess.run([whisper, "-m", str(model), "-l", language, "-f", str(wav16),
                           "-osrt", "-ojf", "-of", str(prefix)],
                          capture_output=True, text=True, timeout=3600)
    if proc.returncode != 0:
        tail = (proc.stderr or proc.stdout or "").strip().splitlines()[-2:]
        raise RuntimeError(f"whisper transcription failed for {video_id}: {' | '.join(tail)}")

    cues: list[dict] = []
    srt_path = Path(str(prefix) + ".srt")
    if srt_path.is_file():
        text = srt_path.read_text(encoding="utf-8", errors="ignore")
        for block in re.split(r"\n\s*\n", text.strip()):
            lines = [ln.strip() for ln in block.splitlines() if ln.strip()]
            timing = next((ln for ln in lines if "-->" in ln), None)
            words = [ln for ln in lines if "-->" not in ln and not ln.isdigit()]
            if not timing or not words:
                continue
            try:
                start_raw, end_raw = [p.strip() for p in timing.split("-->")]

                def to_seconds(value: str) -> float:
                    h, m, s = value.replace(",", ".").split(":")
                    return int(h) * 3600 + int(m) * 60 + float(s)

                cues.append({"start": round(to_seconds(start_raw), 2),
                             "end": round(to_seconds(end_raw), 2),
                             "text": " ".join(words)})
            except Exception:
                continue
    return cues


def fmt_ts(seconds: float) -> str:
    total = int(seconds)
    return f"{total // 60:02d}:{total % 60:02d}"


# --------------------------------------------------------------------------- Gemini

def gemini_generate(system_instruction: str, user_prompt: str, model: str, api_key: str) -> str:
    url = f"https://generativelanguage.googleapis.com/v1beta/models/{model}:generateContent"
    payload = {
        "systemInstruction": {"parts": [{"text": system_instruction}]},
        "contents": [{"role": "user", "parts": [{"text": user_prompt}]}],
        "generationConfig": {"temperature": 0.4},
    }
    request = urllib.request.Request(
        url,
        data=json.dumps(payload).encode("utf-8"),
        headers={"Content-Type": "application/json", "x-goog-api-key": api_key},
        method="POST",
    )
    with urllib.request.urlopen(request, timeout=600) as response:
        data = json.loads(response.read().decode("utf-8", errors="ignore"))
    texts = []
    for candidate in data.get("candidates", []):
        for part in candidate.get("content", {}).get("parts", []):
            if isinstance(part, dict) and part.get("text"):
                texts.append(part["text"])
    if not texts:
        raise RuntimeError(f"Gemini returned no text: {str(data)[:400]}")
    return "\n".join(texts)


def build_user_prompt(profile: dict, candidates: list[dict], blacklist_ids: set[str], args, target_date: date) -> str:
    alias = str(profile.get("alias") or "")
    market = str(profile.get("target_market") or "custom")
    lines = [
        f"Account alias: {alias}",
        f"Target market: {market}",
        f"Manifest date: {target_date.isoformat()}",
        f"Blacklisted video ids already excluded ({len(blacklist_ids)}): do not reuse any of these ids or their timestamp ranges.",
        "",
        "Candidate source videos (with locally transcribed, timestamped cues):",
    ]
    for index, candidate in enumerate(candidates, 1):
        lines.append(
            f"\n[CANDIDATE {index}] id={candidate['id']} channel={candidate.get('channel')} "
            f"duration={candidate.get('duration')}s upload_date={candidate.get('upload_date')}\n"
            f"url={candidate['url']}\ntitle={candidate.get('title')}\ndescription={candidate.get('description', '')[:400]}"
        )
        cues = candidate.get("cues") or []
        if cues:
            lines.append("timestamped transcript (Whisper, mm:ss):")
            lines.append("\n".join(f"[{fmt_ts(c['start'])}-{fmt_ts(c['end'])}] {c['text']}" for c in cues))
        else:
            lines.append("timestamped transcript: (metadata mode - do NOT invent timestamps; if exact cut points cannot be verified from the audio, use chapter-free conservative ranges only where the skill allows, otherwise skip the candidate)")
    lines += [
        "",
        "TASK: Follow the system skill exactly. Output ONLY one assignment: CLIPPER_JOB = { ... }",
        "The object after '=' must be valid JSON (double quotes, true/false/null, no trailing commas, no comments).",
        f'Set "account": "{alias}" and "target_market": "{market}" at the root.',
        "Composite patterns may only be split_screen or split_screen_2x1 (split_screen_2x1 requires overlay_2). Never use pip_card or center_hero.",
        "Every keep_segments range must fall inside the real candidate durations above and must not overlap the blacklisted ranges.",
        "Do not output any explanation outside the assignment.",
    ]
    return "\n".join(lines)


# --------------------------------------------------------------------------- manifest validation

def extract_assignment(text: str) -> str:
    idx = text.find("CLIPPER_JOB")
    if idx < 0:
        raise ValueError("response does not contain CLIPPER_JOB")
    eq = text.find("=", idx)
    start = text.find("{", eq)
    if start < 0:
        raise ValueError("CLIPPER_JOB assignment has no object")
    depth = 0
    in_string = False
    escaped = False
    for i in range(start, len(text)):
        ch = text[i]
        if in_string:
            if escaped:
                escaped = False
            elif ch == "\\":
                escaped = True
            elif ch == '"':
                in_string = False
            continue
        if ch == '"':
            in_string = True
        elif ch == "{":
            depth += 1
        elif ch == "}":
            depth -= 1
            if depth == 0:
                return text[idx:eq + 1] + " " + text[start:i + 1], text[start:i + 1]
    raise ValueError("CLIPPER_JOB object is not closed")


def validate_manifest(text: str, profile: dict, candidates_by_url: dict[str, dict],
                      blacklist_ranges: dict[str, list[tuple[float, float]]]) -> dict:
    assignment, literal = extract_assignment(text)
    ast.parse(assignment)  # syntax gate (pack v2 requirement)
    data = json.loads(literal)
    if not isinstance(data, dict):
        raise ValueError("manifest root is not an object")
    if data.get("schema_version") != 1:
        raise ValueError("schema_version must be 1")
    mode = str(data.get("mode") or "")
    if mode not in ("short_clips", "multi_source_daily", "condense"):
        raise ValueError(f"unsupported mode: {mode!r}")

    alias = str(profile.get("alias") or "")
    if alias:
        data["account"] = alias
    market = str(profile.get("target_market") or "")
    if market in ("US", "ID") and data.get("target_market") not in (None, market):
        raise ValueError(f"target_market {data.get('target_market')!r} does not match profile market {market!r}")

    sources: dict[str, dict] = {}
    for source in data.get("sources") or []:
        sid = str(source.get("source_id") or "")
        url = str(source.get("url") or "")
        match = VIDEO_ID_RE.search(url)
        if not match:
            raise ValueError(f"source {sid} has a non-YouTube url: {url!r}")
        sources[sid] = source
    if data.get("source") and isinstance(data["source"], dict):
        src = data["source"]
        match = VIDEO_ID_RE.search(str(src.get("url") or ""))
        if match:
            sources.setdefault(str(src.get("source_id") or "source_01"), src)

    def duration_for(source_id: str) -> float | None:
        source = sources.get(source_id)
        if source:
            if source.get("duration_seconds"):
                return float(source["duration_seconds"])
            match = VIDEO_ID_RE.search(str(source.get("url") or ""))
            if match:
                candidate = candidates_by_url.get(match.group(1))
                if candidate and candidate.get("duration"):
                    return float(candidate["duration"])
        return None

    def url_id_for(source_id: str) -> str | None:
        source = sources.get(source_id)
        if not source:
            return None
        match = VIDEO_ID_RE.search(str(source.get("url") or ""))
        return match.group(1) if match else None

    def check_ranges(ranges, label: str, source_id: str) -> None:
        duration = duration_for(source_id)
        video_id = url_id_for(source_id)
        previous_end = -1.0
        for seg in ranges or []:
            start = float(seg.get("start_seconds") or 0)
            end = float(seg.get("end_seconds") or 0)
            if end <= start or start < 0 or start < previous_end:
                raise ValueError(f"{label}: invalid or overlapping range {start}-{end}")
            previous_end = end
            if duration and end > duration:
                raise ValueError(f"{label}: range {start}-{end} exceeds source duration {duration}s")
            for used_start, used_end in (blacklist_ranges.get(video_id or "", [])):
                if start < used_end and used_start < end:
                    raise ValueError(f"{label}: range {start}-{end} overlaps blacklisted range {used_start}-{used_end} of video {video_id}")

    check_ranges(data.get("keep_segments") or [], "root keep_segments", next(iter(sources), "source_01"))
    for clip in data.get("clips_data") or []:
        clip_id = str(clip.get("id") or "?")
        check_ranges(clip.get("keep_segments") or [], f"clip {clip_id}", str(clip.get("source_id") or "source_01"))
        composite = clip.get("composite") or {}
        for seg in composite.get("segments") or []:
            pattern = str(seg.get("pattern") or seg.get("layout_mode") or "split_screen").strip()
            if pattern not in ALLOWED_PATTERNS:
                raise ValueError(
                    f"clip {clip_id}: composite pattern {pattern!r} is not allowed (only split_screen / split_screen_2x1)"
                )
            if pattern == "split_screen_2x1" and not seg.get("overlay_2"):
                raise ValueError(f"clip {clip_id}: split_screen_2x1 requires overlay_2")
            for slot in ("anchor", "overlay", "overlay_2"):
                ref = seg.get(slot)
                if isinstance(ref, dict) and ref.get("source_id"):
                    check_ranges([ref], f"clip {clip_id} {slot}", str(ref["source_id"]))
    return data


# --------------------------------------------------------------------------- main

def parse_args(argv=None):
    parser = argparse.ArgumentParser(description="Clipper98 autonomous research: candidates -> Whisper transcripts -> Gemini manifest.")
    parser.add_argument("--account", "--alias", dest="account", required=True, help="profile alias in accounts/profiles.json")
    parser.add_argument("--accounts-dir", default=None, help="folder containing profiles.json (default: exe_dir/accounts or CLIPPER98_ACCOUNTS_DIR)")
    parser.add_argument("--exe", default=None, help="path to Clipper98.exe (tool/model lookup + reports)")
    parser.add_argument("--config", default=str(SCRIPT_DIR / "channels_config.json"), help="channels_config.json path")
    parser.add_argument("--date", default=None, help="manifest date YYYY-MM-DD (default: today)")
    parser.add_argument("--days", type=int, default=0, help="freshness window in days (default: config/profile, ID prefers 7 within 14)")
    parser.add_argument("--source-url", default=None, help="single explicit source video URL (ringkas/custom flow)")
    parser.add_argument("--max-channels", type=int, default=99, help="limit configured channels/searches scanned")
    parser.add_argument("--per-channel", type=int, default=0, help="recent videos per channel opened for metadata (default: config)")
    parser.add_argument("--max-videos", type=int, default=3, help="candidates sent to Gemini after filtering")
    parser.add_argument("--transcript-mode", choices=["whisper", "metadata"], default="whisper",
                        help="whisper = local whisper-cli transcription (default); metadata = titles/durations only, no invented timestamps")
    parser.add_argument("--lang", default=None, help="Whisper language override (default from market: US=en, ID=id, custom=auto)")
    parser.add_argument("--blacklist-csv", default=None, help="local blacklist CSV override (default: profile spreadsheet tab via gviz export)")
    parser.add_argument("--output", default=None, help="manifest output .py path (default: jobs/job_<alias>_<date>.py)")
    parser.add_argument("--model", default=None, help="Gemini model (default: $GEMINI_MODEL or gemini-2.5-flash)")
    parser.add_argument("--validate-only", default=None, help="validate an existing manifest file and exit")
    parser.add_argument("--dry-run", action="store_true", help="list filtered candidates; no transcription, no Gemini call")
    args = parser.parse_args(argv)
    args.date_obj = datetime.strptime(args.date, "%Y-%m-%d").date() if args.date else date.today()
    return args


def main(argv=None) -> int:
    args = parse_args(argv)
    load_dotenv()
    exe_dir = find_exe_dir(args)
    _, profiles = load_profiles(args)
    profile = find_profile(profiles, args.account)
    alias = str(profile.get("alias") or args.account)
    market = str(profile.get("target_market") or "custom")

    if args.validate_only:
        path = Path(args.validate_only)
        if not path.is_file():
            print(f"error: manifest not found: {path}", file=sys.stderr)
            return 1
        try:
            data = validate_manifest(path.read_text(encoding="utf-8-sig"), profile, {}, {})
            print(f"OK: {path} is a valid CLIPPER_JOB manifest (mode={data.get('mode')}, account={data.get('account')})")
            return 0
        except Exception as exc:
            print(f"error: invalid manifest: {exc}", file=sys.stderr)
            return 1

    config_path = Path(args.config)
    config = json.loads(config_path.read_text(encoding="utf-8-sig")) if config_path.is_file() else {}
    log(f"Profile '{alias}' [{market}] skill={profile.get('skill_path')} exe_dir={exe_dir}")

    blacklist_ids, blacklist_ranges = load_blacklist(profile, args)
    candidates = fetch_candidates(profile, config, args, exe_dir)
    before = len(candidates)
    candidates = [c for c in candidates if c["id"] not in blacklist_ids]
    if len(candidates) != before:
        log(f"Blacklist filter removed {before - len(candidates)} candidate(s)")
    if not candidates:
        print("error: no candidate videos left after freshness/blacklist filtering", file=sys.stderr)
        return 1

    for candidate in candidates:
        log(f"  candidate {candidate['id']}  {candidate.get('upload_date') or '?'}  "
            f"{candidate.get('duration')}s  {candidate.get('channel')}  {candidate.get('title')[:80]}")

    output_path = Path(args.output) if args.output else SCRIPT_DIR / "jobs" / f"job_{alias}_{args.date_obj.isoformat()}.py"
    if args.dry_run:
        log(f"DRY RUN: would transcribe {len(candidates)} candidate(s) with Whisper, call Gemini, and write:\nMANIFEST={output_path}")
        return 0

    skill_text, skill_path = read_skill(profile, exe_dir)
    log(f"Skill loaded ({len(skill_text)} chars): {skill_path}")

    language = args.lang or ("en" if market.upper() == "US" else "id" if market.upper() == "ID" else "auto")
    if args.transcript_mode == "whisper":
        with tempfile.TemporaryDirectory(prefix="clipper98-research-") as tmp:
            work = Path(tmp)
            for candidate in candidates:
                log(f"Transcribing {candidate['id']} locally with Whisper ({language})...")
                try:
                    candidate["cues"] = transcribe_whisper(candidate["url"], language, work, exe_dir, candidate["id"])
                    log(f"  {len(candidate['cues'])} cue(s)")
                except SystemExit:
                    raise
                except Exception as exc:
                    warn(f"transcription failed for {candidate['id']}: {exc} (continuing with metadata only)")
                    candidate["cues"] = []
    else:
        for candidate in candidates:
            candidate["cues"] = []

    api_key = os.environ.get("GEMINI_API_KEY") or os.environ.get("GOOGLE_API_KEY") or ""
    if not api_key:
        print("error: GEMINI_API_KEY is not set (.env next to auto_research.py or in the environment)", file=sys.stderr)
        return 1
    model = args.model or os.environ.get("GEMINI_MODEL") or "gemini-2.5-flash"

    prompt = build_user_prompt(profile, candidates, blacklist_ids, args, args.date_obj)
    log(f"Calling Gemini ({model}) with the profile SKILL.md as system instruction...")
    try:
        response_text = gemini_generate(skill_text, prompt, model, api_key)
    except Exception as exc:
        print(f"error: Gemini call failed: {exc}", file=sys.stderr)
        return 1

    candidates_by_url = {c["id"]: c for c in candidates}
    try:
        data = validate_manifest(response_text, profile, candidates_by_url, blacklist_ranges)
    except Exception as exc:
        print(f"error: generated manifest failed validation: {exc}", file=sys.stderr)
        debug_path = output_path.with_suffix(".rejected.txt")
        debug_path.parent.mkdir(parents=True, exist_ok=True)
        debug_path.write_text(response_text, encoding="utf-8")
        print(f"rejected response saved to: {debug_path}", file=sys.stderr)
        return 1

    _, literal = extract_assignment(response_text)
    output_path.parent.mkdir(parents=True, exist_ok=True)
    output_path.write_text("CLIPPER_JOB = " + json.dumps(data, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    log(f"MANIFEST={output_path}")
    log(f"Manifest OK: mode={data.get('mode')} clips={len(data.get('clips_data') or [])} "
        f"segments={len(data.get('keep_segments') or [])} account={data.get('account')}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
