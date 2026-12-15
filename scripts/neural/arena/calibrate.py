"""Copy a checkpoint with explicit residual logit preferences, preserving every learned weight."""
import argparse
import json
import math
from pathlib import Path

KEYS = {"plan", "march", "village", "attack", "safety", "leader", "recruit", "adept",
        "ghost", "scout", "finish", "campaign", "mission", "pressure", "muster", "screen", "opening"}


def calibrate(source, output, tuning):
    if set(tuning) - KEYS or not all(math.isfinite(v) and abs(v) <= 32 for v in tuning.values()):
        raise ValueError("Invalid tuning keys or values")
    model = json.loads(source.read_text(encoding="ascii"))
    if model["format"] != "wesnoth.deep.v1":
        raise ValueError("Expected a deep checkpoint")
    model["tuning"] = {**model.get("tuning", {}), **tuning}
    text = json.dumps(model, separators=(",", ":"), allow_nan=False).replace("],[", "],\n[")
    with output.open("x", encoding="ascii", newline="\n") as f:
        f.write(text + "\n")


if __name__ == "__main__":
    p = argparse.ArgumentParser()
    p.add_argument("source", type=Path)
    p.add_argument("output", type=Path)
    p.add_argument("settings", nargs="+", help="One or more key=value overrides")
    args = p.parse_args()
    changes = dict(item.split("=", 1) for item in args.settings)
    calibrate(args.source, args.output, {k: float(v) for k, v in changes.items()})
