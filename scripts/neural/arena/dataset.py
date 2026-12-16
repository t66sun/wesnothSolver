"""Build bounded replay caches with exactly the same features as the provider."""
import argparse
from concurrent.futures import ThreadPoolExecutor
import hashlib
import json
from pathlib import Path
import struct
import subprocess
import tempfile

import numpy as np

WIDTH = 160
SCHEMAS = {"wesnoth.action.v3": WIDTH, "wesnoth.action.v4": 224}
HEADERS = {b"WSN3": WIDTH, b"WSN4": 224}


def boards(raw):
    if len(raw) <= 8:
        raise ValueError("Invalid or empty cache")
    header, width = struct.unpack_from("<4sI", raw)
    if HEADERS.get(header) != width:
        raise ValueError("Unknown action cache layout")
    offset = 8
    while offset < len(raw):
        if len(raw) - offset < 8:
            raise ValueError("Incomplete header")
        n, y = struct.unpack_from("<II", raw, offset)
        offset += 8
        if not 0 <= y < n <= 32768 or len(raw) - offset < n * width * 4:
            raise ValueError("Invalid decision")
        x = np.frombuffer(raw, dtype="<f4", count=n * width, offset=offset).reshape(n, width)
        offset += n * width * 4
        yield x, y


def subset(x, y, cap, rng):
    if not cap or len(x) <= cap:
        return x, y
    # Preserve captures, attacks, recruits, the stop action and the expert.
    # Fill the remaining budget with strong alternatives and random walks.
    keep = (x[:, 1] == 0) | (x[:, 20] > 0)
    keep[y] = True
    free = np.flatnonzero(~keep)
    k = max(0, cap - keep.sum())
    if k > 0:
        score = x[free, 117] + .05 * x[free, 112]
        contenders = np.argpartition(-score, k // 2)[:k // 2]
        keep[free[contenders]] = True
        keep[rng.choice(np.flatnonzero(~keep), k - len(contenders), replace=False)] = True
    return x[keep], int(keep[:y].sum())


def cache_game(path, examples):
    positions, labels = zip(*examples)
    sizes = np.asarray([len(x) for x in positions], "i")
    raw = np.concatenate(positions)
    if not np.isfinite(raw).all() or np.abs(raw).max() > 1.000001:
        raise ValueError("Unexpected feature range")
    with path.open("wb") as out:
        np.savez(out, features=np.rint(raw * 127.).astype("i1"), sizes=sizes, labels=np.asarray(labels, "i"))


def load_game(path, width=WIDTH):
    with np.load(path, allow_pickle=False) as data:
        x, sizes, y = data["features"], data["sizes"], data["labels"]
    if (x.shape != (sizes.sum(), width) or y.shape != sizes.shape or
            not np.all((0 <= y) & (y < sizes)) or x.dtype != np.int8):
        raise ValueError(f"Invalid game {path}")
    return x, sizes, y


def build(exe, source, output, seed, cap):
    target = output / f"{seed}.npz"
    rng = np.random.default_rng(seed)
    if target.exists():
        raise FileExistsError(target)
    with tempfile.TemporaryDirectory(dir=output) as tmp:
        raw = Path(tmp) / "raw.bin"
        proc = subprocess.run([exe, "--pack", source, raw], check=True,
                              stdout=subprocess.PIPE, text=True, timeout=900)
        total, rows = map(int, proc.stdout.split())
        temp = Path(tmp) / "packed.npz"
        cache_game(temp, (subset(x, y, cap, rng) for x, y in boards(raw.read_bytes())))
        with raw.open("rb") as stream:
            width = HEADERS[stream.read(4)]
        _, sizes, _ = load_game(temp, width)
        if len(sizes) != total:
            raise ValueError(f"Unexpected position count in {source}")
        temp.rename(target)
        with source.open("rb") as f:
            digest = hashlib.file_digest(f, "sha256").hexdigest()
        return dict(seed=seed, positions=total, full=rows, stored=int(sizes.sum()), cap=cap, width=width,
                    sha256=digest)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("exe", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("--jobs", type=int, default=2)
    parser.add_argument("--cap", type=int, default=144, help="Use zero for full validation boards")
    parser.add_argument("--input", nargs="+", type=Path, required=True, help="SEED-directory choices.jsonl files")
    args = parser.parse_args()
    args.output.mkdir(parents=True, exist_ok=True)
    tasks = {}
    for source in args.input:
        seed = int(source.parent.name.removeprefix("seed-").split("-")[0])
        if seed in tasks:
            raise ValueError(f"Repeated seed {seed}")
        tasks[seed] = source
    with ThreadPoolExecutor(args.jobs) as pool, (args.output / "games.jsonl").open("a") as log:
        for record in pool.map(lambda s: build(args.exe, tasks[s], args.output, s, args.cap), sorted(tasks)):
            print(json.dumps(record), file=log, flush=True)
            print(record["seed"], record["positions"], record["stored"], flush=True)


if __name__ == "__main__":
    main()
