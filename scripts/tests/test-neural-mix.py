"""Smoke-test a mixed, strict arena using an installed local copy of the game."""
import argparse
import json
from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "neural" / "arena"))
from matches import Arena, digest


def cross(arena, args):
    games = [(args.model, "classic", 660, i) for i in (1, 2)]
    first, second = arena.series(args.output, games, 2, turns=3)
    assert len(arena.templates) == 15
    pairs = {frozenset((spec["faction"], spec["second"]["faction"])) for _, spec in arena.templates}
    assert len(pairs) == 15 and all(len(pair) == 2 for pair in pairs)
    assert first["faction"] == second["opponent_faction"] == "Undead"
    assert first["opponent_faction"] == second["faction"] == "Loyalists"
    for r in first, second:
        log = (args.output / f"660-{r['seat']}" / "game.log").read_text("utf8")
        assert "MIRROR Revenant / Lieutenant fog=true,true" in log
        assert "OPEN side=1 leader=Revenant gold=100 roster=Dark Adept" in log
        assert "OPEN side=2 leader=Lieutenant gold=100 roster=Bowman" in log
        assert all(r["replies"])
    print("PASS distinct factions and exchanged seats with 15 pairings")


if __name__ == "__main__":
    p = argparse.ArgumentParser()
    p.add_argument("arena", type=Path)
    p.add_argument("output", type=Path)
    p.add_argument("model")
    p.add_argument("--cross", action="store_true")
    args = p.parse_args()
    arena = Arena(args.arena, mix=True)
    if args.cross:
        cross(arena, args)
        sys.exit(0)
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
