"""On-policy clipped PPO with a cross-fitted return baseline and a frozen policy anchor."""
import argparse
from dataclasses import dataclass
import json
from pathlib import Path
import struct
import re

import numpy as np
import torch

from dataset import SCHEMAS
from matches import digest
from policy import restore, export, setup
from critic import COLUMNS, FrozenValue


@dataclass
class Step:
    turn: int
    pick: int
    villages: float
    material: float
    gold: float
    hp: float
    temperature: float
    extra: np.ndarray
    logits: np.ndarray
    x: np.ndarray


def trajectory(raw):
    if len(raw) < 40:
        raise ValueError("Invalid trajectory header")
    magic, width = struct.unpack_from("<4sI", raw)
    if magic != b"WSR1" or width not in SCHEMAS.values():
        raise ValueError("Invalid trajectory header")
    offset, previous = 8, 0
    while offset < len(raw):
        if len(raw)-offset < 32:
            raise ValueError("Incomplete trajectory")
        turn, n, pick, villages, material, gold, hp, temp = struct.unpack_from("<IIIfffff", raw, offset)
        offset += 32
        cells = n * (width + 2)
        if (turn < max(previous, 1) or n > 32 or pick >= max(n, 1) or offset+cells*4 > len(raw)
                or not .049 <= temp <= 4 or not np.isfinite([villages, material, gold, hp]).all()):
            raise ValueError("Invalid recorded decision")
        rows = np.frombuffer(raw, dtype="<f4", count=cells, offset=offset).reshape(n, width+2)
        if not np.isfinite(rows).all():
            raise ValueError("Nonfinite rollout")
        yield Step(turn, pick, villages, material, gold, hp, temp, rows[:, 0], rows[:, 1], rows[:, 2:])
        previous = turn
        offset += cells * 4


def returns(potential, outcome):
    """Discount the actual result slowly and credit changes in the position more locally."""
    target = np.zeros(len(potential), dtype="f")
    trend = 0.
    for i in reversed(range(len(target))):
        if i+1 < len(target):
            trend = .78 * trend + potential[i+1] - potential[i]
        target[i] = outcome * .969 ** (len(target)-i-1) + .85 * trend
    return target


def advantages(x, target, group):
    # Each held-out game receives a ridge baseline fitted to other games.
    # Both seats and both replays of a seed are always in the same fold.
    x = np.asarray(x, dtype=np.float64)
    target = np.asarray(target, dtype=np.float64)
    fold = np.unique(group, return_inverse=True)[1] % 5
    residual = target.copy()
    for j in np.unique(fold):
        train = fold != j
        if not train.any():
            continue
        mean = x[train].mean(0)
        scaled = (x - mean) / x[train].std(0).clip(min=.05)
        design = np.column_stack([scaled, np.ones(len(x))])
        a = design[train]
        beta = np.linalg.solve(a.T @ a + np.eye(a.shape[1]) * 20., a.T @ target[train])
        residual[~train] -= design[~train] @ beta
    return np.clip((residual-residual.mean()) / max(.05, residual.std()), -3., 3.).astype("f")


def masked_log_probs(logits, mask, temp):
    return (logits / temp).masked_fill(~mask, -1e9).log_softmax(-1)


def turn_states(steps):
    result = {}
    for step in steps:
        result.setdefault(step.turn, step)
    return result


def orientation(states, enemies):
    # Opposing inventories are reward labels computed after the game.
    # Neither the actor nor the baseline sees the other seat's private state.
    potential = []
    for turn, us in states.items():
        them = enemies.get(turn)
        if them is None:
            potential.append(potential[-1] if potential else 0.)
            continue
        material = (us.material - them.material) + .6 * (us.gold - them.gold)
        potential.append(.58 * np.tanh(material/60.) + .32 * np.tanh((us.villages-them.villages)/4.)
                         + .1 * (us.hp - them.hp))
    return np.asarray(potential)


def scoreboard(log, seat, count):
    """Construct a post-game economy differential when Classic provided no trace."""
    rows = {}
    side = None
    for line in log.splitlines():
        opening = re.match(r"WD([12]) WD> (?:10000|5000)$", line)
        if opening:
            side = int(opening[1])
        report = re.match(r"WD# turn=(\d+) units=(\d+):\d+ villages=(\d+):\d+ gold=(-?\d+)", line)
        if report and side:
            turn, troops, villages, gold = map(int, report.groups())
            rows[turn, side] = (troops, villages, gold)
            side = None
    potential = np.zeros(count)
    for turn in range(1, count+1):
        if (turn, 1) not in rows or (turn, 2) not in rows:
            # The last leader can die before the second turn report.
            if turn != count or turn == 1:
                raise ValueError(f"Missing scoreboard on turn {turn}")
            potential[turn-1] = potential[turn-2]
            continue
        us, them = rows[turn, seat], rows[turn, 3-seat]
        value = 15 * (us[0]-them[0]) + .6 * (us[2]-them[2])
        potential[turn-1] = .58 * np.tanh(value/60.) + .32 * np.tanh((us[1]-them[1])/4.)
    return potential


def temporal_credit(turns, values, end, outcome, gamma=.969, decay=.8):
    """Generalized advantages over successive sampled decisions by the same seat."""
    if (not 0 <= decay <= 1 or not 0 < gamma <= 1 or len(turns) != len(values) or not len(turns)
            or turns[0] < 1 or turns[-1] > end or any(a > b for a, b in zip(turns, turns[1:]))
            or not np.isfinite(values).all()):
        raise ValueError("Invalid value trajectory")
    result = np.zeros(len(turns), "f")
    carry = 0.
    for i in reversed(range(len(turns))):
        terminal = i+1 == len(turns)
        elapsed = (end if terminal else turns[i+1]) - turns[i]
        following = outcome if terminal else float(values[i+1])
        discount = gamma**elapsed
        delta = discount*following - float(values[i])
        # Decay the trace a little for each action within a turn. Discount
        # outcomes only by game turns so long turns do not erase rewards.
        carry = delta + discount*decay**max(.125, elapsed)*carry
        result[i] = carry
    return result


def training_rows(directory, sha, critic=None, decay=.8):
    schedule = json.loads((directory / "schedule.json").read_text("utf8"))
    results = [json.loads(line) for line in (directory / "results.jsonl").read_text("utf8").splitlines()]
    expected = {tuple(game) for game in schedule["games"]}
    if len(results) != len(expected) or not schedule["rollout"]:
        raise ValueError("Incomplete or deterministic series")
    both = schedule["rollout"]["both"]
    for game in results:
        seat, seed = game["seat"], game["seed"]
        expected.remove((game["model"], game["opponent"], seed, seat))
        if schedule["hashes"][game["model"]] != sha or (both and game["model"] != game["opponent"]):
            raise ValueError("Behavior policy does not match the starting checkpoint")
        game_dir = directory / f"{seed}-{seat}"
        traces = {}
        for index, side in enumerate((seat, 3-seat)):
            if index and game["opponent"] == "classic":
                continue
            trace = list(trajectory((game_dir / f"policy-{side}.wsrt").read_bytes()))
            if len(trace) != game["replies"][index]:
                raise ValueError("Game/trajectory length mismatch")
            traces[side] = trace
        for side, trace in traces.items():
            if side != seat and not both:
                continue
            outcome = dict(win=1, loss=-1, draw=0)[game["result"]] * (1 if side == seat else -1)
            own = turn_states(trace)
            rival = turn_states(traces.get(3-side, []))
            if rival:
                potential = orientation(own, rival)
            else:
                log = (game_dir / "game.log").read_text(encoding="utf8", errors="replace")
                potential = scoreboard(log, side, len(own))
            targets = returns(potential, outcome)
            selected = [step for step in trace if len(step.x)]
            if critic is not None and selected:
                predictions = critic(np.stack([s.x[0, COLUMNS] for s in selected]))
                credit = temporal_credit([s.turn for s in selected], predictions, game["turns"], outcome, decay=decay)
            for i, step in enumerate(selected):
                # Only side-visible pre-decision features feed the control variate.
                z = step.x[0, [5, 6, 7, 9, 10, 69, 73, 75, 76, 78, 79, 80, 82, 85, 86, 88, 89]]
                if step.turn > len(targets):
                    raise ValueError("Nonconsecutive turns")
                row = step, targets[step.turn-1], z, seed
                yield row if critic is None else (*row, credit[i])


def tensor_batch(rows, device, value_mix=0.):
    steps, target, context, groups, *extra_credit = zip(*rows, strict=True)
    if not 0 <= value_mix <= 1 or (value_mix > 0) != bool(extra_credit):
        raise ValueError("Expected a matching critic and value mixing coefficient")
    n = len(steps)
    k = max(len(step.x) for step in steps)
    x = np.zeros((n, k, steps[0].x.shape[1]), "f")
    scores = np.zeros((n, k), "f")
    extra = np.zeros_like(scores)
    valid = np.zeros_like(scores, dtype=bool)
    for i, step in enumerate(steps):
        length = len(step.x)
        x[i, :length] = step.x
        scores[i, :length] = step.logits
        extra[i, :length] = step.extra
        valid[i, :length] = True
    temp = np.asarray([s.temperature for s in steps], dtype="f")[:, None]
    taken = np.asarray([s.pick for s in steps], dtype=np.int64)
    adv = advantages(context, target, groups)
    if value_mix:
        td = np.asarray(extra_credit[0], dtype="f")
        td = np.clip((td - td.mean()) / max(.05, td.std()), -3., 3.)
        adv = (1-value_mix)*adv + value_mix*td
    return tuple(torch.from_numpy(a).to(device) for a in (x, scores, extra, valid, temp, taken, adv))


def update(model, anchor, directory, output, *, seed=51, device=None, epochs=5, lr=1.8e-5,
           batch=512, clip=.16, kl_limit=.012, anchor_weight=.05, entropy=.003,
           critic=None, decay=.8, value_mix=.6):
    device = setup(device, seed)
    net, schema, tuning = restore(model)
    ref, ref_schema, _ = restore(anchor)
    if schema != ref_schema:
        raise ValueError("Cannot anchor a policy with a different schema")
    net.to(device).train()
    ref.to(device).eval()
    estimate = FrozenValue(critic) if critic else None
    rows = list(training_rows(directory, digest(model), estimate, decay))
    if not rows:
        raise ValueError("No policy samples")
    x, scores, extra, mask, temp, pick, adv = tensor_batch(rows, device, value_mix if critic else 0.)
    del rows
    n = len(x)
    old = masked_log_probs(scores, mask, temp)
    q = old.exp()
    index = torch.arange(n, device=device)

    @torch.no_grad()
    def forward(policy):
        return torch.cat([policy(m) for m in x.split(512)]) + extra

    with torch.no_grad():
        err = (forward(net) - scores).abs().masked_fill(~mask, 0).max().item()
        if not err < .002:
            raise ValueError(f"C++/PyTorch rollout discrepancy {err}")
        frozen = masked_log_probs(forward(ref), mask, temp)

    opt = torch.optim.AdamW(net.parameters(), lr=lr, weight_decay=0.)
    steps = []
    for epoch in range(epochs):
        for ids in torch.randperm(n, device=device).split(batch):
            opt.zero_grad(set_to_none=True)
            logits = net(x[ids]) + extra[ids]
            logp = masked_log_probs(logits, mask[ids], temp[ids])
            taken = pick[ids, None]
            ratio = (logp - old[ids]).gather(1, taken).squeeze(1).exp()
            surrogate = torch.minimum(ratio * adv[ids], ratio.clamp(1-clip, 1+clip) * adv[ids])
            guard = (frozen[ids].exp() * (frozen[ids] - logp)).sum(1)
            variation = -(logp.exp() * logp).sum(1)
            loss = (-surrogate + anchor_weight * guard - entropy * variation).mean()
            loss.backward()
            torch.nn.utils.clip_grad_norm_(net.parameters(), .7, error_if_nonfinite=True)
            opt.step()
        with torch.no_grad():
            now = masked_log_probs(forward(net), mask, temp)
            kl = (q * (old-now)).sum(1).mean().item()
            pi = (now-old)[index, pick].exp()
            change = (now.argmax(1) != old.argmax(1)).float().mean().item()
            steps.append(dict(epoch=epoch+1, kl=kl, changed=change, gain=float(((pi-1)*adv).mean()),
                              clipped=float(((pi-1).abs() > clip).float().mean())))
            if kl >= kl_limit:
                break
    if kl > max(.08, 4*kl_limit):
        raise ValueError(f"KL step too large ({kl}), retry with a smaller learning rate")
    export(net, output, schema, tuning)
    stats = dict(behavior=digest(model), anchor=digest(anchor), output=digest(output),
                 samples=n, games=len(json.loads((directory / "schedule.json").read_text("utf8"))["games"]),
                 max_logit_error=err, seed=seed, epochs=epochs, lr=lr, batch=batch, clip=clip, kl_limit=kl_limit,
                 anchor_weight=anchor_weight, entropy=entropy, updates=steps)
    if critic:
        stats.update(critic=digest(critic), decay=decay, value_mix=value_mix)
    (directory / "update.json").write_text(json.dumps(stats, indent=2), encoding="utf8")
    print(f"PPO {n} samples, error={err:.6f}, {len(steps)} epochs, KL={kl:.5f}, changed={change:.3%}", flush=True)
    return stats


if __name__ == "__main__":
    p = argparse.ArgumentParser()
    p.add_argument("model", type=Path)
    p.add_argument("anchor", type=Path)
    p.add_argument("directory", type=Path)
    p.add_argument("output", type=Path)
    p.add_argument("--seed", type=int, default=51)
    p.add_argument("--lr", type=float, default=1.8e-5)
    p.add_argument("--epochs", type=int, default=5)
    p.add_argument("--device")
    p.add_argument("--critic", type=Path)
    p.add_argument("--decay", type=float, default=.8)
    p.add_argument("--value-mix", type=float, default=.6)
    update(**vars(p.parse_args()))
