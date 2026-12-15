"""Smoke-test a mixed, strict arena using an installed local copy of the game."""
import argparse
import json
from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "neural" / "arena"))
from matches import Arena, digest


if __name__ == "__main__":
    p = argparse.ArgumentParser()
    p.add_argument("arena", type=Path)
    p.add_argument("output", type=Path)
    p.add_argument("model")
    args = p.parse_args()
    arena = Arena(args.arena, mix=True)
    matches = [(args.model, "default", seed, seat) for seed in range(660, 666) for seat in (1, 2)]
    series = arena.series(args.output, matches, 2, turns=3)
    assert len(series) == 12
    assert {r["faction"] for r in series} == {
        "Loyalists", "Undead", "Drakes", "Rebels", "Knalgan Alliance", "Northerners"}
    schedule = json.loads((args.output / "schedule.json").read_text("utf8"))
    for first, second in zip(series[::2], series[1::2], strict=True):
        assert first["seed"] == second["seed"] and first["seat"] == 1 and second["seat"] == 2
        assert first["leader"] == second["leader"] and first["faction"] == second["faction"]
        for game in (first, second):
            assert game["replies"][0] > 0 and game["replies"][1] == 0
            log = args.output / f"{game['seed']}-{game['seat']}" / "game.log"
            assert digest(log) == game["log_sha256"]
            assert f"MIRROR {game['leader']} / {game['leader']} fog=true,true" in log.read_text("utf8")
            assert schedule["templates"][str(game["seed"])]["leader"] == game["leader"]
    print("PASS six mirrored rosters, both seats, default AI, recorded seeds and matching log hashes")
