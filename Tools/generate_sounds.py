#!/usr/bin/env python3
"""Generate the game's sound effects with the ElevenLabs sound effects API.

Reads Audio/sounds.json and writes Audio/Sfx/<id>.mp3 (or <id>_1.mp3 .. for variants).
Files that already exist are skipped, so the script can be re-run after a failure,
and a single sound can be redone by deleting its file (or with --force ID).

The API key comes from the ELEVENLABS_API_KEY environment variable, or from a file
named by --key-file. Never commit the key.

  python3 Tools/generate_sounds.py --dry-run          # show what would be made and the estimate
  python3 Tools/generate_sounds.py --budget 14000     # generate, stopping before the credit budget
  python3 Tools/generate_sounds.py --force cough      # redo one sound
"""
import argparse
import json
import os
import sys
import time
import urllib.error
import urllib.request

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
MANIFEST = os.path.join(ROOT, "Audio", "sounds.json")
OUT_DIR = os.path.join(ROOT, "Audio", "Sfx")
LOG = os.path.join(ROOT, "Audio", "generation_log.json")
URL = "https://api.elevenlabs.io/v1/sound-generation?output_format=mp3_44100_128"
CREDITS_PER_SECOND_ESTIMATE = 40


def files_for(sound):
    n = sound.get("variants", 1)
    if n == 1:
        return [sound["id"] + ".mp3"]
    return [f"{sound['id']}_{i}.mp3" for i in range(1, n + 1)]


def generate(key, sound, model):
    body = {
        "text": sound["prompt"],
        "duration_seconds": sound["duration"],
        "prompt_influence": sound.get("influence", 0.45),
        "loop": bool(sound.get("loop", False)),
        "model_id": model,
    }
    req = urllib.request.Request(URL, data=json.dumps(body).encode(), method="POST",
                                 headers={"xi-api-key": key, "Content-Type": "application/json",
                                          "Accept": "audio/mpeg"})
    with urllib.request.urlopen(req, timeout=180) as resp:
        cost = resp.headers.get("character-cost") or resp.headers.get("x-character-count")
        return resp.read(), int(cost) if cost and cost.isdigit() else None


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--budget", type=int, default=14000, help="stop before spending more credits than this")
    ap.add_argument("--dry-run", action="store_true")
    ap.add_argument("--force", nargs="*", default=[], help="sound ids to regenerate even if present")
    ap.add_argument("--only", nargs="*", default=[], help="only these sound ids")
    ap.add_argument("--model", default="eleven_text_to_sound_v2")
    ap.add_argument("--key-file")
    args = ap.parse_args()

    sounds = json.load(open(MANIFEST, encoding="utf-8"))["sounds"]
    os.makedirs(OUT_DIR, exist_ok=True)
    log = json.load(open(LOG)) if os.path.exists(LOG) else {"spent": 0, "files": {}}

    todo = []
    for s in sounds:
        if args.only and s["id"] not in args.only:
            continue
        for f in files_for(s):
            if s["id"] in args.force or not os.path.exists(os.path.join(OUT_DIR, f)):
                todo.append((s, f))

    est = sum(s["duration"] * CREDITS_PER_SECOND_ESTIMATE for s, _ in todo)
    print(f"{len(todo)} files to make, about {est:.0f} credits (estimate {CREDITS_PER_SECOND_ESTIMATE}/s)")
    if args.dry_run:
        for s, f in todo:
            print(f"  {f:28s} {s['duration']:>5}s loop={s.get('loop', False)}")
        return

    key = os.environ.get("ELEVENLABS_API_KEY")
    if args.key_file:
        key = open(args.key_file).read().strip()
    if not key:
        sys.exit("Set ELEVENLABS_API_KEY or pass --key-file")

    spent = 0
    rate = CREDITS_PER_SECOND_ESTIMATE
    for s, f in todo:
        if spent + s["duration"] * rate > args.budget:
            print(f"Stopping: next file would pass the budget ({spent} spent)")
            break
        for attempt in range(3):
            try:
                audio, cost = generate(key, s, args.model)
                break
            except urllib.error.HTTPError as e:
                msg = e.read().decode(errors="replace")[:300]
                print(f"  {f}: HTTP {e.code} {msg}")
                if e.code in (401, 402, 403, 422):
                    sys.exit(1)
                time.sleep(5 * (attempt + 1))
            except Exception as e:  # network hiccup
                print(f"  {f}: {e}")
                time.sleep(5 * (attempt + 1))
        else:
            print(f"  {f}: giving up")
            continue
        with open(os.path.join(OUT_DIR, f), "wb") as out:
            out.write(audio)
        if cost:
            spent += cost
            rate = max(rate, cost / s["duration"])
        log["spent"] = log.get("spent", 0) + (cost or 0)
        log["files"][f] = {"cost": cost, "duration": s["duration"], "prompt": s["prompt"], "model": args.model}
        json.dump(log, open(LOG, "w"), indent=1)
        print(f"  {f:28s} {len(audio) // 1024:>4} KB  cost {cost}  total {spent}")
    print(f"Done. Spent {spent} credits this run, {log['spent']} in total.")


if __name__ == "__main__":
    main()
