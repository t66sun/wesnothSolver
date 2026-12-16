"""Weight demonstrations by their game result or blend two compatible raw scorers."""
import argparse
import json
import math
from pathlib import Path

import numpy as np
import torch

from matches import RESULT
from policy import Policy, export, restore


def credit(folder, seed, length, strength):
    """Use terminal rewards as training weights without adding inference features."""
    last = (folder / "game.log").read_text("utf8", errors="replace").strip().splitlines()[-1]
    result = RESULT.fullmatch(last)
    if not result or int(result[2]) != seed or length != int(result[5]) + int(result[6]):
        raise ValueError(f"Inconsistent recorded game {folder}")
    outcome = {"win": 1, "loss": -1, "draw": 0}[result[1]]
    side, end = int(result[3]), int(result[4])
    weights = []
    with (folder / "choices.jsonl").open(encoding="utf8") as f:
        for line in f:
            p = json.loads(line)
            if p["side"] not in (1, 2) or not 1 <= p["turn"] <= end:
                raise ValueError(f"Invalid frame in {folder}")
            reward = outcome if p["side"] == side else -outcome
            weights.append(math.exp(strength * reward * .975 ** (end-p["turn"])))
    if len(weights) != length:
        raise ValueError(f"Replay length mismatch in {folder}")
    return np.asarray(weights, dtype="f")


def reweight(data, roots, strength):
    if not 0 < strength <= 3:
        raise ValueError("Expected a credit scale between zero and three")
    by_seed = {}
    for root in roots:
        for source in root.glob("**/choices.jsonl"):
            name = source.parent.name.split("-")[0]
            if name.isdigit() and int(name) in data.seeds:
                key = int(name)
                if key in by_seed:
                    raise ValueError(f"Repeated seed {key}")
                by_seed[key] = source.parent
    if not by_seed:
        raise ValueError("No matching training games")
    w = []
    for seed, length in zip(data.seeds, data.lengths, strict=True):
        values = (credit(by_seed[seed], seed, length, strength) if seed in by_seed
                  else np.ones(length, dtype="f"))
        w.append(values)
    weights = np.concatenate(w)
    data.weight = torch.from_numpy(weights / weights.mean()).to(data.x.device)
    return sorted(by_seed)


@torch.no_grad()
def blend(a, b, ratio):
    """Run two independent subnetworks in one ordinary block-diagonal checkpoint."""
    left, right = a.linear(), b.linear()
    if len(left) != len(right) or not 0 <= ratio <= 1:
        raise ValueError("Expected matching depths and a convex mixing coefficient")
    net = Policy([l.out_features+r.out_features for l, r in zip(left[:-1], right[:-1])],
                 inputs=left[0].in_features)
    for i, (l, r, out) in enumerate(zip(left, right, net.linear(), strict=True)):
        if i+1 == len(left):
            out.weight.copy_(torch.cat([l.weight * (1-ratio), r.weight * ratio], 1))
            out.bias.copy_(l.bias * (1-ratio) + r.bias * ratio)
        else:
            matrix = torch.cat([l.weight, r.weight]) if not i else torch.block_diag(l.weight, r.weight)
            out.weight.copy_(matrix)
            out.bias.copy_(torch.cat([l.bias, r.bias]))
    return net.eval()


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("first", type=Path)
    parser.add_argument("second", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("--ratio", type=float, default=.5)
    args = parser.parse_args()
    a, schema, tuning = restore(args.first)
    b, other, prefs = restore(args.second)
    if schema != other or tuning != prefs:
        parser.error("Expected identical schemas and preferences")
    if args.output.exists():
        parser.error("Expected a fresh output file")
    export(blend(a, b, args.ratio), args.output, schema, tuning)
