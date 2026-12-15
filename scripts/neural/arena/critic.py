"""Learn the final game score from a single player's visible economic and tactical state."""
import argparse
import json
from pathlib import Path

import numpy as np
import torch
from torch.nn import functional as F

from policy import Policy, setup

# The actor, destination and hidden units must not influence the current state.
COLUMNS = (5, 6, 7, 9, 10, 69, 74, 80, 82, 83, 84, 85, 86, 87, 88, 89)
FIELDS = ("gold", "time_of_day", "turn_fraction", "own_units", "visible_enemies", "leader_risk",
          "dusk_next", "threatened_units", "controlled_villages", "enemy_villages", "free_villages",
          "leader_health", "close_enemies", "home_pressure", "own_army", "visible_army")


def samples(directories):
    """Retain at most one sampled decision per player turn, with that player's result."""
    from reinforce import trajectory
    states, targets, seeds = [], [], []
    seen = set()
    for folder in directories:
        schedule = json.loads((folder / "schedule.json").read_text("utf8"))
        expected = {tuple(g) for g in schedule["games"]}
        if not schedule["rollout"] or len(expected) != len(schedule["games"]):
            raise ValueError(f"Expected a rollout with unique games in {folder}")
        for line in (folder / "results.jsonl").read_text("utf8").splitlines():
            g = json.loads(line)
            seed, seat = g["seed"], g["seat"]
            key = g["model"], g["opponent"], seed, seat
            if key not in expected or (seed, seat) in seen or seat not in (1, 2):
                raise ValueError("Unexpected or duplicate rollout game")
            expected.remove(key)
            seen.add((seed, seat))
            outcome = {"win": 1., "draw": .5, "loss": 0.}[g["result"]]
            for i, side in enumerate((seat, 3-seat)):
                if i and not schedule["rollout"]["both"]:
                    continue
                path = folder / f"{seed}-{seat}" / f"policy-{side}.wsrt"
                last, count = 0, 0
                for step in trajectory(path.read_bytes()):
                    count += 1
                    if not len(step.x) or step.turn == last:
                        continue
                    visible = step.x[:, COLUMNS]
                    if (visible != visible[0]).any() or (np.abs(visible[0]) > 1).any():
                        raise ValueError("Value inputs must be bounded and independent of the action")
                    states.append(visible[0].copy())
                    targets.append(1. - outcome if i else outcome)
                    seeds.append(seed)
                    last = step.turn
                if count != g["replies"][i] or last > g["turns"]:
                    raise ValueError(f"Inconsistent game and trace in {path}")
        if expected:
            raise ValueError(f"Partial rollout in {folder}")
    if not states:
        raise ValueError("No sampled turns")
    return np.stack(states), np.array(targets, "f"), np.array(seeds, "i")


def split(ids):
    # All seats of a seed stay together, even with multiple factions or sessions.
    bucket = np.asarray(ids, dtype=np.int64) % 10
    return bucket < 8, bucket == 8, bucket == 9


class FrozenValue:
    """Convert the separate critic's final score to the signed reward scale used by PPO."""
    def __init__(self, path):
        obj = json.loads(path.read_text("ascii"))
        if obj["format"] != "wesnoth.value.v1" or tuple(obj["inputs"]) != FIELDS:
            raise ValueError("Incompatible value inputs")
        self.layers = []
        width = len(FIELDS)
        for layer in obj["layers"]:
            w, b = (np.asarray(layer[key], dtype="f") for key in ("weights", "bias"))
            if (b.ndim != 1 or not 1 <= b.size <= 256 or w.shape != (b.size, width)
                    or not np.isfinite(w).all() or not np.isfinite(b).all()):
                raise ValueError("Invalid value layer")
            self.layers.append((w.T.copy(), b))
            width = b.size
        if not 2 <= len(self.layers) <= 6 or width != 1:
            raise ValueError("Expected a scalar value network")

    def __call__(self, x):
        for index, (w, b) in enumerate(self.layers):
            x = x @ w + b
            if index + 1 < len(self.layers):
                x = np.maximum(x, .05*x)
        return np.tanh(.5*x[:, 0])


def save(path, arrays):
    with path.open("xb") as f:
        np.savez(f, x=arrays[0], y=arrays[1], seeds=arrays[2])
    print(f"{path.name}  {len(arrays[1])} states, {len(set(arrays[2]))} seeds")


def dataset(paths):
    parts = []
    seen = set()
    for path in paths:
        with np.load(path, allow_pickle=False) as data:
            x, y, ids = data["x"], data["y"], data["seeds"]
        if (x.shape != (len(y), len(FIELDS)) or y.shape != ids.shape or not len(y) or ids.ndim != 1
                or not np.issubdtype(ids.dtype, np.integer) or not np.isfinite(x).all()
                or np.abs(x).max() > 1 or not np.isin(y, [0., .5, 1.]).all()):
            raise ValueError(f"Invalid outcome data in {path}")
        if seen.intersection(ids):
            raise ValueError("Repeated seed across value datasets")
        seen.update(ids)
        parts.append((x, y, ids))
    return tuple(np.concatenate(items) for items in zip(*parts))


def train(args):
    x, y, ids = dataset(args.data)
    train_mask, validation, test = split(ids)
    if not all(m.any() for m in (train_mask, validation, test)):
        raise ValueError("Need whole seeds in all three splits")
    args.output.mkdir(parents=True, exist_ok=False)
    device = setup("cpu", args.seed)
    x, y = torch.from_numpy(x).float(), torch.from_numpy(y).float()
    net = Policy(args.widths, args.dropout, inputs=len(FIELDS)).to(device)
    opt = torch.optim.AdamW(net.parameters(), lr=args.lr, weight_decay=.01)
    train_ids = torch.where(torch.from_numpy(train_mask))[0]

    @torch.no_grad()
    def measure(mask):
        pred = net.eval()(x[mask])
        score = y[mask]
        decisive = score != .5
        accuracy = ((pred[decisive] > 0) == (score[decisive] > .5)).float()
        return dict(turns=len(score), seeds=len(set(ids[mask])), brier=float((pred.sigmoid()-score).square().mean()),
                    constant=float((score-.5).square().mean()), loss=float(F.binary_cross_entropy_with_logits(pred, score)),
                    accuracy=float(accuracy.mean()) if len(accuracy) else None)

    best = float("inf")
    saved = None
    for epoch in range(1, args.epochs + 1):
        net.train()
        for ix in train_ids[torch.randperm(len(train_ids))].split(256):
            opt.zero_grad(set_to_none=True)
            loss = F.binary_cross_entropy_with_logits(net(x[ix]), y[ix])
            loss.backward()
            torch.nn.utils.clip_grad_norm_(net.parameters(), 1., error_if_nonfinite=True)
            opt.step()
        valid = measure(validation)
        if valid["loss"] < best:
            best = valid["loss"]
            saved = epoch, valid, {k: p.detach().clone() for k, p in net.state_dict().items()}
        if saved and epoch - saved[0] >= 12:
            break
    epoch, valid, params = saved
    net.load_state_dict(params)
    metrics = dict(epoch=epoch, seed=args.seed, train=measure(train_mask), valid=valid, test=measure(test))
    layers = [dict(weights=m.weight.tolist(), bias=m.bias.tolist()) for m in net.linear()]
    model = dict(format="wesnoth.value.v1", inputs=FIELDS, layers=layers)
    (args.output / "critic.json").write_text(json.dumps(model, separators=(",", ":"), allow_nan=False), "ascii")
    (args.output / "metrics.json").write_text(json.dumps(metrics, indent=2, allow_nan=False), "ascii")
    print(json.dumps(metrics))


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    commands = parser.add_subparsers(dest="action", required=True)
    pack = commands.add_parser("pack")
    pack.add_argument("output", type=Path)
    pack.add_argument("rounds", nargs="+", type=Path)
    fit = commands.add_parser("fit")
    fit.add_argument("output", type=Path)
    fit.add_argument("data", nargs="+", type=Path)
    fit.add_argument("--widths", type=int, nargs="+", default=[48, 24])
    fit.add_argument("--seed", type=int, default=933)
    fit.add_argument("--epochs", type=int, default=90)
    fit.add_argument("--lr", type=float, default=.002)
    fit.add_argument("--dropout", type=float, default=.05)
    args = parser.parse_args()
    if args.action == "pack":
        save(args.output, samples(args.rounds))
    else:
        train(args)
