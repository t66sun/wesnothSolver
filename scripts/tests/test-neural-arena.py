"""Exercise the C++ deep policy boundary without a game or PyTorch installation."""
import argparse
import json
import math
import os
from pathlib import Path
import random
import struct
import subprocess
import tempfile


def run(*args, data="", ok=True, cwd=None, env=None):
    p = subprocess.run([exe, *args], input=data, capture_output=True, cwd=cwd, text=True, timeout=20, env=env)
    assert p.returncode == (0 if ok else 2), (args, p.stdout[:150], p.stderr)
    return p.stdout


def write(path, data):
    path.write_text(json.dumps(data), encoding="utf8")


def forward(net, x):
    for i, layer in enumerate(net["layers"]):
        x = [b + sum(w * v for w, v in zip(row, x, strict=True))
             for b, row in zip(layer["bias"], layer["weights"], strict=True)]
        if i < len(net["layers"]) - 1:
            x = [max(v, .05 * v) for v in x]
    return x[0]


def example():
    actor = dict(type="Revenant", at=2002, side=1, hp=32, maxHp=48, moves=5, speed=5,
                 attacks=1, level=2, cost=27, leader=True, statue=False, reach=[2002, 3002],
                 defense=[60], alignment=-1, resistance=[20], moveCost=[1],
                 weapons=[dict(damage=8, count=3, ranged=False)])
    enemy = dict(actor, at=4002, hp=13, side=-1, leader=False, reach=[4002, 3002])
    return dict(protocol=1, id=1, type="decide", budgetMs=8000, model="test.wsnn",
                turn=5, lastTurn=40, campaign=False, fog=True, signpost=0, spawn=2002,
                tod=0, nextTod=-25, gold=20, units=[actor, enemy],
                tiles=[[2002, 0, 1, 6], [2001, 0, 0, 2], [3002, 0, -1, 1], [4002, 0, 0, 0]],
                roster=[dict(index=1, cost=16, hp=28, level=1, recall=-1, type="Dark Adept")],
                choice=dict(type="attack", **{"from": 2002}, to=3002, target=4002, weapon=1))


def check(root):
    schema = json.loads(run("--schema"))
    keys = schema["inputs"]
    assert schema["id"] == "wesnoth.action.v3" and len(set(keys)) == len(keys) == 160
    rng = random.Random(14)
    layers = []
    width = len(keys)
    for n in [48, 37, 16, 1]:
        layers.append(dict(weights=[[rng.uniform(-.25, .25) for _ in range(width)] for _ in range(n)],
                           bias=[rng.uniform(-.3, .3) for _ in range(n)]))
        width = n
    net = dict(format="wesnoth.deep.v1", schema=schema["id"], inputs=keys, layers=layers)
    models = root / "models"
    models.mkdir()
    path = models / "test.wsnn"
    write(path, net)
    pos = example()
    line = json.dumps(pos) + "\n"
    rows = json.loads(run("--score", path, data=line))["rows"]
    assert [r["action"]["type"] for r in rows] == ["end", "recruit", "move", "attack"]
    for row in rows:
        assert all(math.isfinite(v) and abs(v) <= 1.000001 for v in row["x"])
        assert abs(row["score"] - forward(net, row["x"])) < 2e-5
    assert rows[3]["x"][keys.index("capture")] == 1
    assert rows[3]["x"][keys.index("target_wound")] > .5
    inp = root / "positions.jsonl"
    inp.write_text(line, encoding="utf8")
    out = root / "positions.bin"
    run("--pack", inp, out)
    data = out.read_bytes()
    assert struct.unpack_from("<4sIII", data) == (b"WSN3", len(keys), len(rows), 3)
    packed = list(struct.iter_unpack(f"<{len(keys)}f", data[16:]))
    assert len(packed) == len(rows)
    for r, p in zip(rows, packed, strict=True):
        assert max(abs(a - b) for a, b in zip(r["x"], p, strict=True)) < 1e-6
    for bad in (dict(net, inputs=keys[::-1]), dict(net, layers=layers[:-1]),
                dict(net, layers=[layers[0]] * 8), dict(net, schema="wesnoth.action.v2"),
                dict(net, tuning={"village": 1001})):
        write(path, bad)
        run("--score", path, ok=False)
    # Make the recruit the highest logit and the end action the runner-up.
    w = [0] * len(keys)
    w[3] = 100
    w[0] = 80
    net["layers"] = [dict(weights=[w], bias=[0]), dict(weights=[[1]], bias=[0])]
    write(path, net)
    for legal, kind in [(True, "recruit"), (False, "end")]:
        results = dict(protocol=1, id=2, budgetMs=1000, type="results", results=[legal])
        query, reply = map(json.loads, run(data=line + json.dumps(results) + "\n", cwd=root).splitlines())
        assert query["id"] == 1 and query["queries"] == [dict(type="legal", hire=1, to=2001)]
        assert reply["id"] == 2 and reply["type"] == kind
    run(data=line, cwd=root, ok=False)
    # A campaign objective must still work with a badly calibrated end logit.
    campaign = dict(pos, campaign=True, turn=1, gold=100)
    net["tuning"] = {"mission": 1, "pressure": 1, "muster": 1}
    w[3] = 0
    write(path, net)
    allowed = dict(protocol=1, id=2, budgetMs=1000, type="results", results=[True])
    for goal in [0, 3002]:
        campaign["signpost"] = goal
        raw = json.dumps(campaign) + "\n" + (json.dumps(allowed) + "\n" if not goal else "")
        answers = list(map(json.loads, run(data=raw, cwd=root).splitlines()))
        if goal:
            assert answers[-1]["type"] == "move" and answers[-1]["to"] == goal
        else:
            assert answers[-1]["type"] == "recruit"
    assert json.loads(run(data=line, cwd=root))["type"] == "end"
    # A protected hero must not leave cover to attack through a cluster.
    net["tuning"]["screen"] = 1
    w[0] = 0
    w[2] = 99
    write(path, net)
    hero = dict(pos["units"][0], hero=True, leader=False)
    pursuer = dict(pos["units"][1], at=4003, reach=[4003, 3003])
    camp = dict(campaign, signpost=0, turn=5, roster=[], units=[hero, pos["units"][1], pursuer],
                tiles=campaign["tiles"] + [[4003, 0, 0, 0], [3003, 0, 0, 0]])
    assert json.loads(run(data=json.dumps(camp)+"\n", cwd=root))["type"] != "attack"
    w[2] = 0
    w[0] = 80
    write(path, net)
    net["tuning"]["opening"] = 1
    write(path, net)
    solo = dict(pos, turn=1, units=[dict(pos["units"][0], attacks=0)])
    response = run(data=json.dumps(solo)+"\n"+json.dumps(allowed)+"\n", cwd=root)
    assert json.loads(response.splitlines()[-1])["type"] == "recruit"
    print("PASS isolated opening with no visible enemies")
    print("PASS campaign mustering, escape priority, protected heroes and isolation from duels")
    if options.rollout:
        pos.update(side=1, roster=[])
        baseline = json.dumps(pos) + "\n"
        env = dict(os.environ, WSNN_TRACE=str(root), WSNN_SIDE="1", WSNN_SEED="35",
                   WSNN_RATE="1", WSNN_TEMP=".7", WSNN_TOP="4")
        action = json.loads(run(data=baseline, cwd=root, env=env))
        raw = (root / "policy-1.wsrt").read_bytes()
        assert struct.unpack_from("<4sI", raw) == (b"WSR1", 160)
        turn, n, pick, villages, value, gold, hp, temp = struct.unpack_from("<IIIfffff", raw, 8)
        assert (turn, n, pick, action["type"]) == (5, 3, 0, "end")
        assert abs(temp - .7) < .00001 and abs(hp - 2/3) < 1e-6
        assert gold == 20 and villages == 0 and value == 0
        assert len(raw) == 40+3*162*4
        print("PASS on-policy sampling, trajectory shape and game-side observations")
    print("PASS deep schema, forward, packed examples, malformed models and legal queries")


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("exe", type=Path)
    parser.add_argument("--rollout", action="store_true")
    options = parser.parse_args()
    exe = options.exe.resolve(strict=True)
    with tempfile.TemporaryDirectory() as tmp:
        check(Path(tmp))
