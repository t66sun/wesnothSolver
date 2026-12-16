"""Compare Classic with two mutually hostile default AIs in offline 3-player games.

Run on Windows with Python 3.10+ and WESNOTH_EXE pointing to the game:
    python scripts/benchmarks/bench-threeway.py --output scratch/threeway-01 --jobs 2

Every original map is played from each seat with the same faction, leader and
seed. Wesnoth does not guarantee deterministic matches even for a fixed seed.
"""
import argparse
import csv
import os
from pathlib import Path
import re
import shutil
import subprocess
import tempfile
import threading
import time
from concurrent.futures import ThreadPoolExecutor

MAPS = ("multiplayer_3p_Morituri", "multiplayer_Alirok_Marsh", "multiplayer_Island_of_the_Horatii")
LEADERS = {"Undead": "Deathblade", "Rebels": "Elvish Captain", "Loyalists": "Lieutenant"}
# Only public scenario settings are inspected. No extra facts reach the solver.
AUDIT = """
local bot=wesnoth.require '~add-ons/WesDuel/bot.lua'
local evaluate=bot.evaluation
function bot:evaluation(cfg,data)
    if not data.seq then
        std_print('FFA START '..wesnoth.scenario.id..' '..#wesnoth.sides)
        for i=1,#wesnoth.sides do
            local s=wesnoth.sides[i]
            std_print('FFA SIDE '..i..' '..s.team_name..' '..tostring(s.fog)..' '..tostring(s.shroud)..' '..s.village_gold..' '..s.controller)
            for j=i+1,#wesnoth.sides do
                std_print('FFA ENEMY '..i..' '..j..' '..tostring(wesnoth.sides.is_enemy(i,j)))
            end
        end
    end
    local score=evaluate(self,cfg,data)
    -- A game-ending attack can unwind execution without its WD! acknowledgement.
    std_print('FFA PICK '..data.seq..' '..(wesnoth.ms_since_init()-data.began)..' '..data.limit..' '..data.mode..' '..data.turn)
    return score
end
return bot
"""


def build(root, peer):
    compiler = Path(os.environ["WINDIR"]) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
    subprocess.run([compiler, "/nologo", "/platform:x64", "/optimize+", "/codepage:65001",
                    f"/out:{peer}", "/main:CampaignPeer", "/r:System.IO.Compression.dll",
                    *sorted((root / "src").glob("*.cs")), root / "tests/CampaignPeer.cs"], check=True)


def play(args, peer, scenario, seed, seat):
    name = f"{scenario}-{seed}-{seat}"
    log_path = args.output / (name + ".log")
    leader = LEADERS[args.faction]
    with tempfile.TemporaryDirectory(prefix="WesDuel-3p-") as temp:
        game_dir = Path(temp)
        addon = game_dir / "data/add-ons/WesDuel"
        addon.mkdir(parents=True)
        for module in ("board.lua", "bot.lua"):
            shutil.copyfile(args.root / "src" / module, addon / module)
        ai = (args.root / "src/ai.cfg").read_text(encoding="utf-8")
        (addon / "ai.cfg").write_text(ai.replace("WesDuel/bot.lua", "WesDuel/audit.lua"), encoding="utf-8")
        (addon / "audit.lua").write_text(AUDIT, encoding="utf-8")
        answer = addon / "answer.txt"
        answer.write_bytes(b"0 0\n")
        cmd = [args.game, "--wnoconsole", "--no-log-to-file", "--nogui", "--nodelay", "--nosound",
               "--exit-at-end", "--multiplayer", "--era", "era_default", "--log-info=ai/testing,ai/config",
               "--userdata-dir", temp, "--userconfig-dir", temp, "--usercache-dir", str(game_dir / "cache"),
               "--scenario", scenario, "--rng-seed", str(seed), "--turns", str(args.turns)]
        for i in (1, 2, 3):
            cmd += ["--controller", f"{i}:ai", "--side", f"{i}:{args.faction}", "--parm", f"{i}:fog:yes",
                    "--parm", f"{i}:type:{leader}", "--parm", f"{i}:village_gold:2"]
        cmd += ["--ai-config", f"{seat}:~add-ons/WesDuel/ai.cfg"]
        opts = dict(creationflags=subprocess.CREATE_NO_WINDOW, cwd=temp)
        env = dict(os.environ, SDL_VIDEODRIVER="dummy", SDL_AUDIODRIVER="dummy")
        start = time.monotonic()
        with log_path.open("xb") as log, subprocess.Popen(
            [peer, "classic", ""], stdin=subprocess.PIPE, stdout=subprocess.PIPE, **opts
        ) as engine:
            if engine.stdout.readline().strip() != b"READY classic":
                raise RuntimeError(f"{name}: Classic failed to start")
            with subprocess.Popen(cmd, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, env=env, **opts) as game:
                # If either end of the exchange gets stuck, stop this match only.
                timer = threading.Timer(args.timeout, lambda: (game.kill(), engine.kill()))
                timer.daemon = True
                timer.start()
                try:
                    for line in game.stdout:
                        if not line.startswith(b"WD? "):
                            log.write(line)
                            continue
                        _, seq, board = line.strip().split(b" ", 2)
                        if board.startswith(b"B,"):
                            h = board.split(b";", 1)[0].split(b",")
                            # Save the light schedule and active seat, never the board itself.
                            log.write(b"FFA TOD " + b" ".join((seq, h[3], h[4], h[7], h[8], h[16])) + b"\n")
                        engine.stdin.write(board + b"\n")
                        engine.stdin.flush()
                        reply = engine.stdout.readline().strip()
                        if not reply:
                            raise RuntimeError(f"{name}: missing Classic reply")
                        for attempt in range(50):
                            try:
                                answer.write_bytes(seq + b" " + reply + b"\n")
                                break
                            except PermissionError:
                                time.sleep(0.001)
                        else:
                            raise RuntimeError(f"{name}: response file locked")
                    engine.stdin.close()
                    if game.wait() or engine.wait(timeout=5):
                        raise RuntimeError(f"{name}: game or solver failed")
                finally:
                    timer.cancel()
                    if game.poll() is None:
                        game.kill()
                    if engine.poll() is None:
                        engine.kill()
        elapsed = round(time.monotonic() - start, 2)
        result = audit(log_path.read_text(encoding="utf-8", errors="replace"), scenario, seed, seat, args.faction)
        result["WallSeconds"] = elapsed
        print(name, result["Result"], "turn", result["Turn"], flush=True)
        return result


def audit(log, scenario, seed, seat, faction):
    lines = set(log.splitlines())

    def require(condition, problem):
        if not condition:
            raise ValueError(f"{scenario} seed {seed} seat {seat}: {problem}")

    require(f"FFA START {scenario} 3" in lines, "wrong map or player count")
    for i, team in enumerate(("north", "east", "west"), 1):
        require(f"FFA SIDE {i} {team} true false 2 ai" in lines, "wrong team, vision, income or controller")
        if i != seat:
            require(f"ai/testing: AI_IDENTIFIER {i}: ai_default_rca" in log, "default AI missing")
        for j in range(i + 1, 4):
            require(f"FFA ENEMY {i} {j} true" in lines, "alliance detected")
    require("Successfully read AI configuration from file '~add-ons/WesDuel/ai.cfg'" in log, "missing AI")
    require("stack traceback" not in log and not re.search(r"\d\d:\d\d:\d\d error ", log), "game error")
    require(f"turn=1 units=1:0 villages=0:0 gold=100 leader={LEADERS[faction]}:- sides=3 fog=true" in log,
            "unexpected opening position")
    sides = re.findall(r"^FFA TOD \d+ (\d+) ", log, re.MULTILINE)
    require(set(sides) == {str(seat)}, "wrong solver seat")
    winner = re.findall(r"ai/testing: WINNER: (\d+)", log)
    draws = log.count("ai/testing: DRAW:")
    turns = re.findall(r"ai/testing: GAME_END_TURN: (\d+)", log)
    require(len(winner) + draws == 1 and len(turns) == 1, "ambiguous game result")
    victor = int(winner[0]) if winner else 0
    result = "draw" if draws else "win" if victor == seat else "loss"
    actions = re.findall(r"^WD! (\d+) (\d+) (\d+) (\S+) (\d+) (\S+)", log, re.MULTILINE)
    # Wesnoth unwinds the final winning attack before Lua can print WD!.
    terminal = int(bool(winner) and len(sides) == len(actions) + 1)
    require(actions and len(actions) + terminal == len(sides), "incomplete action stream")
    require(log.count("WD> ") == len(sides), "missing request")
    choices = re.findall(r"^FFA PICK (\d+) (\d+) (\d+) (\S+) (\d+)", log, re.MULTILINE)
    require(len(choices) == len(sides), "incomplete decision log")
    for index, (number, ms, budget, mode, turn) in enumerate(choices):
        previous = choices[index - 1][4] if index else None
        expected = 10000 if not index else 5000 if turn != previous else 1000
        require(int(number) == index + 1 and int(budget) == expected, "wrong sequence or time budget")
        require(mode == "cli" and int(ms) <= expected, "timeout or fallback")
        if index < len(actions):
            ack = actions[index]
            require(ack[0] == number and ack[2:5] == (budget, mode, turn), "wrong action acknowledgement")
    return dict(Map=scenario, Seed=seed, Side=seat, Faction=faction, Leader=LEADERS[faction], Result=result,
                Winner=victor, Turn=int(turns[0]), LastPlayedTurn=int(choices[-1][4]), Steps=len(sides),
                UnacknowledgedTerminal=terminal, Skipped=log.count(" skipped"),
                MaxStepMs=max((int(a[1]) for a in choices if a[2] == "1000"), default=0),
                MaxTurnMs=max((int(a[1]) for a in choices if a[2] == "5000"), default=0),
                OpeningMs=int(choices[0][1]))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path, required=True, help="New folder for logs and results.csv")
    parser.add_argument("--root", type=Path, default=Path(__file__).resolve().parents[2])
    parser.add_argument("--game", type=Path, default=os.getenv("WESNOTH_EXE"))
    parser.add_argument("--jobs", type=int, default=1, choices=(1, 2))
    parser.add_argument("--seed", type=int, default=53232)
    parser.add_argument("--turns", type=int, default=60)
    parser.add_argument("--timeout", type=int, default=480, help="Safety timeout per game in seconds")
    parser.add_argument("--faction", choices=LEADERS, default="Undead")
    parser.add_argument("--maps", choices=MAPS, default=MAPS, nargs="+")
    args = parser.parse_args()
    if not args.game or not args.game.is_file():
        parser.error("provide --game or set WESNOTH_EXE")
    args.game = args.game.resolve()
    if len(set(args.maps)) != len(args.maps) or min(args.turns, args.timeout) < 1:
        parser.error("choose distinct maps and a positive turn cap and timeout")
    args.output.mkdir(parents=True)
    cases = [(scenario, args.seed + MAPS.index(scenario), seat) for scenario in args.maps for seat in (1, 2, 3)]
    with tempfile.TemporaryDirectory(prefix="WesDuel-bench-") as work:
        peer = Path(work) / "CampaignPeer.exe"
        build(args.root, peer)
        with ThreadPoolExecutor(max_workers=args.jobs) as pool, (args.output / "results.csv").open(
            "x", newline="", encoding="utf-8"
        ) as output:
            writer = None
            for result in pool.map(lambda case: play(args, peer, *case), cases):
                if writer is None:
                    writer = csv.DictWriter(output, fieldnames=result)
                    writer.writeheader()
                writer.writerow(result)
                output.flush()


if __name__ == "__main__":
    main()
