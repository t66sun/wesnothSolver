"""Launch isolated, fogged, headless games through the strict two-session host."""
import argparse
from concurrent.futures import ThreadPoolExecutor, as_completed
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import time

RESULT = re.compile(r"RESULT (win|loss|draw) seed=(\d+) side=([12]) turns=(\d+) orders=(\d+):(\d+) maxMs=(\d+):(\d+)")


def digest(path):
    with path.open("rb") as f:
        return hashlib.file_digest(f, "sha256").hexdigest()


class Arena:
    def __init__(self, path, mix=False):
        self.root = Path(path).resolve()
        self.cfg = json.loads((self.root / "arena.json").read_text(encoding="utf8"))
        self.templates = [(self.root, self.cfg)]
        if mix:
            for config in sorted((self.root / "variants").glob("*/arena.json")):
                spec = json.loads(config.read_text("utf8"))
                if spec["engine"] != self.cfg["engine"] or spec["game"] != self.cfg["game"]:
                    raise ValueError("Mixed arenas must share one provider and game")
                self.templates.append((config.parent, spec))
            if len(self.templates) < 2:
                raise ValueError("No alternate rosters found")
        self.host = self.root / "bin" / "NeuralArena.exe"
        self.package = self.root / "bin" / "engines" / self.cfg["engine"]
        self.models = self.package / "models"
        self.identity = {p.name: digest(p) for p in
                         (self.host, self.host.parent / "WesDuel.exe", self.package / "NeuralDemo.exe")}

    def play(self, output, model, opponent, seed, seat, turns, rollout):
        folder = output / f"{seed}-{seat}"
        template, c = self.templates[seed % len(self.templates)]
        shutil.copytree(template / "template", folder)
        log = folder / "game.log"
        other = c.get("second", c)
        players = [c, other] if "second" in c else [c]
        fields = ["|".join(player[name] for player in players) for name in ("faction", "leader", "roster")]
        command = [self.host, c["game"], folder, *fields, str(seed),
                   str(seat), c["engine"], model, str(turns)]
        if opponent == "default":
            command.append("@default")
        elif opponent != "classic":
            command.append(opponent)
        env = {k: v for k, v in os.environ.items() if not k.startswith("WSNN_")}
        if rollout:
            env.update(WSNN_TRACE=str(folder), WSNN_SIDE=str(0 if rollout["both"] else seat),
                       WSNN_SEED=str(seed * 2 + seat), WSNN_RATE=str(rollout["rate"]),
                       WSNN_TEMP=str(rollout["temperature"]), WSNN_TOP=str(rollout["top"]))
        start = time.monotonic()
        with log.open("wb") as stream:
            code = subprocess.run(command, env=env, stdout=stream, stderr=subprocess.STDOUT,
                                  creationflags=subprocess.CREATE_NO_WINDOW, timeout=335).returncode
        text = log.read_text(encoding="utf8", errors="replace")
        m = RESULT.fullmatch(text.strip().splitlines()[-1]) if text.strip() else None
        if code or not m or int(m[2]) != seed or int(m[3]) != seat or text.count("CHECK side=") != 2:
            raise RuntimeError(f"Invalid game, inspect {log}")
        if rollout:
            for i in ((seat,) if opponent == "classic" else (1, 2)):
                if not (folder / f"policy-{i}.wsrt").is_file():
                    raise RuntimeError(f"Missing side {i} rollout in {folder}")
        us, them = (c, other) if seat == 1 else (other, c)
        result = dict(seed=seed, seat=seat, model=model, opponent=opponent, result=m[1], turns=int(m[4]),
                      faction=us["faction"], leader=us["leader"], log_sha256=digest(log),
                      opponent_faction=them["faction"], opponent_leader=them["leader"],
                      replies=[int(m[5]), int(m[6])], max_ms=[int(m[7]), int(m[8])],
                      elapsed=round(time.monotonic() - start, 2))
        (folder / "result.json").write_text(json.dumps(result), encoding="ascii")
        return result

    def series(self, output, games, jobs, turns=40, rollout=None):
        output = Path(output).resolve()
        output.mkdir(parents=True, exist_ok=False)
        if not games or any(g[0] in ("classic", "default") or g[3] not in (1, 2) for g in games):
            raise ValueError("Expected an external learner and valid seats")
        if rollout and any(g[1] == "default" or (rollout["both"] and g[0] != g[1]) for g in games):
            raise ValueError("A rollout needs two sessions and dual sampling requires self-play")
        files = {m for pair in games for m in pair[:2] if m not in ("classic", "default")}
        if any(not re.fullmatch(r"[\w.-]+\.wsnn", name) for name in files):
            raise ValueError("Expected a model filename")
        if len(set(g[2:] for g in games)) != len(games):
            raise ValueError("Duplicate seed/seat")
        if not 1 <= jobs <= 6 or not 1 <= turns <= 100:
            raise ValueError("Expected 1..6 workers and 1..100 turns")
        config = dict(arena=self.cfg, hashes=self.identity | {m: digest(self.models / m) for m in sorted(files)},
                      templates={str(g[2]): self.templates[g[2] % len(self.templates)][1] for g in games},
                      games=games, rollout=rollout, turns=turns)
        (output / "schedule.json").write_text(json.dumps(config, indent=2), encoding="utf8")
        start = time.monotonic()
        with ThreadPoolExecutor(jobs) as pool, (output / "results.jsonl").open("a") as log:
            pending = [pool.submit(self.play, output, *game, turns, rollout) for game in games]
            results = []
            for done in as_completed(pending):
                result = done.result()
                results.append(result)
                print(json.dumps(result), file=log, flush=True)
                print(f'{result["seed"]}-{result["seat"]} {result["result"]} T{result["turns"]} '
                      f'{result["elapsed"]}s {len(results)}/{len(games)}', flush=True)
        counts = [sum(g["result"] == name for g in results) for name in ("win", "loss", "draw")]
        print(f"Series W/L/D {counts}, {time.monotonic() - start:.1f}s", flush=True)
        return sorted(results, key=lambda g: (g["seed"], g["seat"]))


def options(args):
    return dict(both=args.both, rate=args.rate, top=args.top, temperature=args.temperature)


def match_args(p):
    p.add_argument("arena", type=Path)
    p.add_argument("output", type=Path)
    p.add_argument("model")
    p.add_argument("--opponent", default="classic")
    p.add_argument("--seed", type=int, required=True)
    p.add_argument("--pairs", type=int, default=4)
    p.add_argument("--turns", type=int, default=40)
    p.add_argument("--jobs", type=int, default=3)
    p.add_argument("--both", action="store_true")
    p.add_argument("--mix", action="store_true", help="Rotate prepared roster templates by seed")
    p.add_argument("--temperature", type=float, default=.75)
    p.add_argument("--rate", type=float, default=.55)
    p.add_argument("--top", type=int, default=16)


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    match_args(parser)
    parser.add_argument("--rollout", action="store_true")
    args = parser.parse_args()
    if args.both and args.model != args.opponent:
        parser.error("A dual rollout requires the same model on both seats")
    schedule = [(args.model, args.opponent, seed, side)
                for seed in range(args.seed, args.seed + args.pairs) for side in (1, 2)]
    Arena(args.arena, mix=args.mix).series(args.output, schedule, args.jobs, args.turns,
                                           options(args) if args.rollout else None)
