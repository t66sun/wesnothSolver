"""Play uninterrupted native Heir to the Throne campaigns on HARD, on Windows."""
import argparse
from concurrent.futures import ThreadPoolExecutor
import gzip
from hashlib import sha256
import json
import os
from pathlib import Path
import shutil
import subprocess
import uuid
import threading
import time

ROOT = Path(__file__).resolve().parents[2]
FIRST = "01_The_Elves_Besieged"
LAST = "25_HttT_Epilogue"
# Wesnoth 1.18.8 can silently load NORMAL in a noninteractive campaign launch.
# The initial declaration has no snapshot, units, replay, or custom economy.
START = """version="1.18.8"
abbrev="HttT"
campaign="Heir_To_The_Throne"
campaign_define="CAMPAIGN_HEIR_TO_THE_THRONE"
campaign_name="Heir to the Throne"
campaign_type="scenario"
core="default"
difficulty="HARD"
end_credits=no
era_id="era_default"
active_mods="SolverDriver"
label="HttT-The Elves Besieged"
[multiplayer]
  mp_use_map_settings=yes
  mp_campaign="Heir_To_The_Throne"
  mp_scenario="01_The_Elves_Besieged"
  experience_modifier=100
[/multiplayer]
[carryover_sides_start]
  random_seed="{seed:08x}"
  random_calls=0
  next_scenario="01_The_Elves_Besieged"
[/carryover_sides_start]
"""


def check_start(profile, seed):
    """Check the game's own replay/autosaves, independent of the input file."""
    for save in (profile / "saves").glob("*.gz"):
        with gzip.open(save, "rt", encoding="utf-8") as stream:
            header = stream.read(131072)
        if ('campaign="Heir_To_The_Throne"' in header and 'difficulty="HARD"' in header
                and FIRST in header and f'random_seed="{seed:08x}"' in header):
            return save.name
    raise RuntimeError(f"Missing HARD start with seed {seed} in {profile}")


def send(answer, seq, reply):
    if not reply:
        raise RuntimeError("Classic closed its command stream")
    temp = answer.with_suffix(".tmp")
    temp.write_bytes(seq + b" " + reply + b"\n")
    for attempt in range(80):
        try:
            os.replace(temp, answer)
            return
        except PermissionError:
            if attempt == 79:
                raise
            time.sleep(0.001)


def run(game, folder, seed):
    profile = folder / str(seed)
    saves = profile / "saves"
    saves.mkdir(parents=True)
    (saves / "fresh").write_text(START.format(seed=seed), encoding="utf-8")
    addon = profile / "data/add-ons/WesDuel"
    addon.mkdir(parents=True)
    for source in ("src/board.lua", "src/bot.lua", "gui/attach.lua"):
        shutil.copyfile(ROOT / source, addon / Path(source).name)
    shutil.copyfile(ROOT / "tests/httt-driver.cfg", addon / "_main.cfg")
    (addon / "active.txt").write_text("WesDuel")
    answer = addon / "answer.txt"
    answer.write_text("0 0\n")
    # A no-op plugin allows headless single-player execution. Only the normal
    # adapter is installed. --debug enables its Lua bridge. Never load
    # fortune.lua or patch campaign content.
    plugin = profile / "noop.lua"
    plugin.write_text("return function() end\n")
    command = [game, "--wnoconsole", "--no-log-to-file", "--nogui", "--nodelay", "--nosound",
               "--debug", "--load", "fresh", "--plugin", plugin, "--log-none=halo", "--exit-at-end",
               "--userdata-dir", profile, "--userconfig-dir", profile,
               "--usercache-dir", profile / "cache", "--rng-seed", str(seed)]
    opts = dict(cwd=profile, creationflags=subprocess.CREATE_NO_WINDOW, stdout=subprocess.PIPE)
    result = dict(seed=seed, chapters=[], decisions=0, late=0, max_ms=0, lost=[], outcome="incomplete")
    opened = False
    progress = time.monotonic()
    with subprocess.Popen([folder / "peer.exe", "classic", ""], stdin=subprocess.PIPE, **opts) as peer:
        if peer.stdout.readline().strip() != b"READY classic":
            raise RuntimeError("Classic peer did not start")
        with subprocess.Popen(command, stderr=subprocess.STDOUT, **opts) as proc:
            def watch():
                while proc.poll() is None:
                    if time.monotonic() - progress > 60:
                        proc.kill()
                        return
                    time.sleep(1)

            threading.Thread(target=watch, daemon=True).start()
            try:
                with (profile / "game.log").open("w", encoding="utf-8", buffering=1) as log:
                    for raw in proc.stdout:
                        if raw.startswith(b"WesDuel WD? "):
                            progress = time.monotonic()
                            _, _, seq, frame = raw.split(b" ", 3)
                            peer.stdin.write(frame)
                            peer.stdin.flush()
                            send(answer, seq, peer.stdout.readline().strip())
                            continue
                        line = raw.decode("utf-8", "replace").strip()
                        print(line, file=log)
                        fields = line.split()
                        if line.startswith("WesDuel STOP ") and not line.startswith("WesDuel STOP finished"):
                            break
                        if line.startswith("WesDuel PICK "):
                            ms, limit = map(int, fields[3:5])
                            result["decisions"] += 1
                            result["max_ms"] = max(result["max_ms"], ms)
                            result["late"] += int(ms > limit)
                        if line.startswith("HT TURN "):
                            progress = time.monotonic()
                            if not opened and fields[2:] != [FIRST, "1", "12", "100"]:
                                raise RuntimeError("Unexpected opening difficulty or scenario")
                            opened = True
                        if line.startswith("HT LOST ") and fields[4] == "1" and fields[5] in (
                                "Konrad", "Delfador", "Kalenz", "Li'sar"):
                            result["lost"].append(fields[5])
                        if line.startswith("HT EVENT "):
                            progress = time.monotonic()
                            scene, turn, event = fields[2:5]
                            if event == "prestart":
                                if int(scene[:2]) != len(result["chapters"]) + 1:
                                    raise RuntimeError("Repeated or skipped scenario: " + scene)
                                result["chapters"].append(dict(id=scene))
                            if event in ("defeat", "victory"):
                                result["chapters"][-1].update(result=event, turn=int(turn))
                                print(seed, scene, turn, event, flush=True)
                            if event == "defeat":
                                result["outcome"] = "defeat"
                                break
                            if scene == LAST and event == "prestart":
                                if all(c.get("result") == "victory" for c in result["chapters"][:-1]):
                                    result["outcome"] = "victory"
                                break
            finally:
                if proc.poll() is None:
                    proc.kill()
                peer.stdin.close()
    if not opened or not result["decisions"]:
        raise RuntimeError(f"No Classic turns in {profile}")
    result["verified_save"] = check_start(profile, seed)
    (profile / "result.json").write_text(json.dumps(result, indent=2))
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--game", default=os.getenv("WESNOTH_EXE"), type=Path)
    parser.add_argument("--seeds", type=int, nargs="+", required=True)
    parser.add_argument("--jobs", type=int, default=1)
    args = parser.parse_args()
    if not args.game or not args.game.is_file() or args.jobs < 1:
        parser.error("Set WESNOTH_EXE or pass --game and use a positive job count")
    if len(set(args.seeds)) != len(args.seeds) or any(s <= 0 or s >= 2**31 for s in args.seeds):
        parser.error("Use distinct positive 31-bit seeds")
    parent = ROOT / "scratch/httt"
    parent.mkdir(parents=True, exist_ok=True)
    folder = parent / uuid.uuid4().hex
    folder.mkdir()
    print(folder, flush=True)
    compiler = Path(os.environ["WINDIR"]) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
    solver = ROOT / "release/WesDuel.exe"
    plan = dict(sha256=sha256(solver.read_bytes()).hexdigest(), seeds=args.seeds)
    (folder / "plan.json").write_text(json.dumps(plan, indent=2))
    shutil.copyfile(solver, folder / solver.name)
    try:
        subprocess.run([compiler, "/nologo", "/platform:x64", "/optimize+", "/r:WesDuel.exe",
                        "/out:peer.exe", ROOT / "tests/CampaignPeer.cs"], cwd=folder, check=True)
        with ThreadPoolExecutor(max_workers=args.jobs) as pool:
            results = list(pool.map(lambda seed: run(args.game.resolve(), folder, seed), args.seeds))
        (folder / "results.json").write_text(json.dumps(results, indent=2))
        print(sum(r["outcome"] == "victory" for r in results), "of", len(results), "campaigns won")
        if any(r["outcome"] == "incomplete" for r in results):
            raise SystemExit("Incomplete campaign. Inspect game.log")
    finally:
        (folder / solver.name).unlink(missing_ok=True)
        (folder / "peer.exe").unlink(missing_ok=True)


if __name__ == "__main__":
    main()
