"""Add small, auditable ReLU preferences directly to an exported policy."""
import argparse
from copy import deepcopy
import json
import math
from pathlib import Path

import numpy as np


def coefficients(keys, terms):
    w = np.zeros((len(keys), len(terms)), dtype=np.float32)
    for j, item in enumerate(terms):
        for key, value in item["weights"].items():
            w[keys.index(key), j] = value
    bias = np.asarray([term.get("bias", 0.) for term in terms], dtype=np.float32)
    if not np.isfinite(w).all() or not np.isfinite(bias).all():
        raise ValueError("Nonfinite selector")
    return w, bias


def gates(keys, terms, x):
    w, bias = coefficients(keys, terms)
    return np.maximum(x @ w + bias, 0.)


def augment(data, terms):
    """Embed g * max(w.x+b, 0) without changing the trained subnetwork.

    A pair of paths carries z and -z through otherwise independent leaky
    ReLUs. For L hidden layers, a negative input is attenuated by .05**L.
    The output coefficients cancel that leak exactly in real arithmetic.
    """
    if data["format"] != "wesnoth.deep.v1" or not terms:
        raise ValueError("Expected a deep policy and at least one adjustment")
    weights, bias = coefficients(data["inputs"], terms)
    layers = data["layers"]
    count = 2 * len(terms)
    if any(len(layer["bias"]) + count > 256 for layer in layers[:-1]):
        raise ValueError("The adjusted policy exceeds the provider width limit")
    for depth, layer in enumerate(layers[:-1]):
        cols = len(layer["weights"][0])
        if depth:
            for row in layer["weights"]:
                row.extend([0.] * count)
        for i in range(count):
            if depth == 0:
                sign = 1 - 2 * (i % 2)
                values = (weights[:, i//2] * sign).tolist()
                offset = float(bias[i//2] * sign)
            else:
                values = [0.] * (cols + count)
                values[cols+i] = 1.
                offset = 0.
            layer["weights"].append(values)
            layer["bias"].append(offset)
    leak = .05 ** (len(layers)-1)
    for term in terms:
        gain = term["gain"] / (1 - leak**2)
        if not math.isfinite(gain) or abs(gain) > 100:
            raise ValueError("Invalid logit change")
        layers[-1]["weights"][0].extend([gain, gain*leak])


def remove_preferences(data, terms):
    """Recover the preceding policy only when the full recipe round-trips."""
    count = 2 * len(terms)
    layers = data["layers"]
    if not count or len(layers) < 2 or any(len(layer["bias"]) <= count for layer in layers[:-1]):
        raise ValueError("The model cannot contain this recipe")
    base = deepcopy(data)
    for depth, layer in enumerate(base["layers"]):
        if depth < len(layers) - 1:
            del layer["weights"][-count:]
            del layer["bias"][-count:]
        if depth:
            for row in layer["weights"]:
                del row[-count:]
    check = deepcopy(base)
    augment(check, terms)
    if check != data:
        raise ValueError("The recipe does not reproduce the supplied model")
    return base


def step_direction(fisher, gradient, budget):
    # The local KL estimate of a step d is d.T @ F @ d / 2.
    if not 0 < budget < .25:
        raise ValueError("Expected a small positive KL budget")
    d = np.linalg.solve(fisher + np.eye(len(gradient))*.003, gradient)
    scale = math.sqrt(2 * budget / max(1e-14, d @ fisher @ d))
    return d * min(scale, 4 / max(1e-10, np.abs(d).max()))


def estimate(keys, terms, batches, pool, budget):
    """Fit one shared change across recorded policies using each one's own probabilities."""
    from matches import digest
    from reinforce import training_rows, advantages
    weights, bias = coefficients(keys, terms)
    n = len(terms)
    samples = 0
    gradient = np.zeros(n)
    fisher = np.zeros((n, n))
    seen = set()
    for batch in batches:
        schedule = json.loads((batch / "schedule.json").read_text("utf8"))
        ids = {(g[2], g[3]) for g in schedule["games"]}
        if seen.intersection(ids):
            raise ValueError("Duplicate game")
        seen.update(ids)
        model = pool / schedule["games"][0][0]
        if json.loads(model.read_text("ascii"))["inputs"] != keys:
            raise ValueError("Incompatible replay schema")
        examples = list(training_rows(batch, digest(model)))
        steps, target, context, groups = zip(*examples)
        adv = advantages(context, target, groups)
        for step, reward in zip(steps, adv):
            x = np.maximum(step.x @ weights + bias, 0.) / step.temperature
            prob = np.exp((step.logits - step.logits.max()) / step.temperature)
            prob /= prob.sum()
            centered = x - prob @ x
            gradient += reward * centered[step.pick]
            fisher += (centered * prob[:, None]).T @ centered
            samples += 1
    delta = step_direction(fisher / samples, gradient / samples, budget)
    print(f"{len(seen)} games, {samples} samples, local KL {delta @ fisher @ delta / (2*samples):.6f}")
    for term, gain in zip(terms, delta, strict=True):
        term["gain"] = float(gain)


if __name__ == "__main__":
    p = argparse.ArgumentParser()
    p.add_argument("model", type=Path)
    p.add_argument("recipe", type=Path)
    p.add_argument("output", type=Path)
    mode = p.add_mutually_exclusive_group()
    mode.add_argument("--batches", type=Path, nargs="+")
    mode.add_argument("--remove", action="store_true", help="Recover the parent of an exact recipe")
    p.add_argument("--budget", type=float, default=.006)
    args = p.parse_args()
    policy = json.loads(args.model.read_text("ascii"))
    changes = json.loads(args.recipe.read_text("utf8"))
    if args.remove:
        policy = remove_preferences(policy, changes)
    else:
        if args.batches:
            estimate(policy["inputs"], changes, args.batches, args.model.parent, args.budget)
        augment(policy, changes)
    text = json.dumps(policy, separators=(",", ":"), allow_nan=False).replace("],[", "],\n[")
    if len(text)+1 > 4*1024*1024:
        p.error("Adapted model is too large")
    with args.output.open("x", encoding="ascii", newline="\n") as f:
        f.write(text + "\n")
    if args.remove:
        print(f"Recovered the policy before {len(changes)} preferences")
    else:
        for term in changes:
            print(f'{term["name"]} {term["gain"]:+.4f}')
