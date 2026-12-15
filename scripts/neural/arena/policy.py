"""Listwise policy shared by imitation learning and on-policy updates."""
from itertools import groupby
import json
from pathlib import Path
import random
import subprocess

import numpy as np
import torch
from torch import nn

from dataset import WIDTH, SCHEMAS, load_game


class Policy(nn.Module):
    def __init__(self, widths, dropout=0., *, inputs=WIDTH):
        super().__init__()
        if not 1 <= len(widths) <= 5 or not all(0 < w <= 256 for w in widths):
            raise ValueError("Width must be 1..256 for each of 1..5 hidden layers")
        layers = []
        prev = inputs
        for n in widths:
            layer = nn.Linear(prev, n)
            nn.init.kaiming_normal_(layer.weight, a=.05)
            nn.init.zeros_(layer.bias)
            layers.extend([layer, nn.LeakyReLU(.05), nn.Dropout(dropout)])
            prev = n
        layers.append(nn.Linear(prev, 1))
        self.net = nn.Sequential(*layers)

    def forward(self, features):
        return self.net(features).squeeze(-1)

    def linear(self):
        return [layer for layer in self.net if isinstance(layer, nn.Linear)]


def schema_from(exe):
    schema = json.loads(subprocess.check_output([exe, "--schema"], timeout=20))
    if len(schema["inputs"]) != SCHEMAS.get(schema["id"]) or len(set(schema["inputs"])) != len(schema["inputs"]):
        raise ValueError("Expected a v3 or v4 provider")
    return schema


def export(net, path, schema, tuning=None):
    if net.linear()[0].in_features != len(schema["inputs"]):
        raise ValueError("Wrong policy input width")
    layers = []
    for layer in net.linear():
        layers.append(dict(weights=layer.weight.detach().cpu().tolist(), bias=layer.bias.detach().cpu().tolist()))
    data = dict(format="wesnoth.deep.v1", schema=schema["id"], inputs=schema["inputs"],
                layers=layers, tuning=tuning or {})
    if "value" in schema:
        data["value"] = schema["value"]
    text = json.dumps(data, separators=(",", ":"), allow_nan=False)
    text = text.replace("],[", "],\n[") + "\n"
    if len(text) > 4 * 1024 * 1024:
        raise ValueError("Model is too large for the provider")
    with path.open("w", encoding="ascii", newline="\n") as f:
        # Keep rows short enough to inspect a single neuron in a diff.
        f.write(text)


def restore(path):
    data = json.loads(Path(path).read_text("ascii"))
    if data["format"] != "wesnoth.deep.v1" or len(data["inputs"]) != SCHEMAS.get(data["schema"]):
        raise ValueError("Expected a deep policy")
    net = Policy([len(layer["bias"]) for layer in data["layers"][:-1]], inputs=len(data["inputs"]))
    with torch.no_grad():
        for layer, obj in zip(net.linear(), data["layers"], strict=True):
            layer.weight.copy_(torch.tensor(obj["weights"]))
            layer.bias.copy_(torch.tensor(obj["bias"]))
    schema = {"id": data["schema"], "inputs": data["inputs"]}
    if "value" in data:
        schema["value"] = data["value"]
    return net.eval(), schema, data.get("tuning", {})


class BatchSet:
    """Keep the replay in signed bytes. Expand only the current bucket on the accelerator."""
    def __init__(self, folder, device, max_seed=None, *, width=WIDTH):
        files = sorted(Path(folder).glob("*.npz"))
        self.seeds = [int(p.stem) for p in files if max_seed is None or int(p.stem) <= max_seed]
        if not self.seeds:
            raise ValueError(f"No games in {folder}")
        self.lengths = []
        self.weight = None
        sizes, labels, chunks = [], [], []
        for seed in self.seeds:
            x, n, y = load_game(Path(folder) / f"{seed}.npz", width)
            self.lengths.append(len(n))
            chunks.append(torch.from_numpy(x))
            sizes.extend(n.tolist())
            labels.extend(y.tolist())
        self.x = torch.empty((sum(sizes), width), dtype=torch.int8, device=device)
        i = 0
        for chunk in chunks:
            self.x[i:i+len(chunk)].copy_(chunk)
            i += len(chunk)
        self.y = torch.tensor(labels, device=device)
        self.n = torch.tensor(sizes, device=device)
        self.start = self.n.cumsum(0) - self.n
        self.buckets = {}
        def width(i):
            return (sizes[i] + 31) // 32 * 32
        for cap, indices in groupby(sorted(range(len(sizes)), key=width), key=width):
            self.buckets[cap] = torch.tensor(list(indices), device=device)

    def batches(self, batch_size, shuffle=True):
        device = self.x.device
        batches = []
        for cap, ids in self.buckets.items():
            if shuffle:
                ids = ids[torch.randperm(len(ids), device=device)]
            # Limit peak memory with unusually large legal move sets.
            for idx in ids.split(max(1, min(batch_size, 32768 // cap))):
                batches.append((cap, idx))
        if shuffle:
            random.shuffle(batches)
        for cap, idx in batches:
            cols = torch.arange(cap, device=device).unsqueeze(0)
            mask = cols < self.n[idx, None]
            rows = torch.where(mask, self.start[idx, None] + cols, 0)
            batch = self.x[rows].float() / 127., mask, self.y[idx]
            yield batch if self.weight is None else (*batch, self.weight[idx])


def setup(device, seed):
    torch.set_num_threads(3)
    random.seed(seed)
    np.random.seed(seed)
    torch.manual_seed(seed)
    if not device:
        device = "cuda" if torch.cuda.is_available() else "cpu"
    return torch.device(device)
