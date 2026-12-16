"""Native v4 features, combat projections and model compatibility tests."""
import argparse
import json
from pathlib import Path
import struct
import subprocess
import tempfile
import unittest


def invoke(*args, board=None, cwd=None, valid=True):
    p = subprocess.run([exe, *args], input=json.dumps(board)+"\n" if board else "",
                       capture_output=True, text=True, timeout=30, cwd=cwd)
    if p.returncode != (0 if valid else 2):
        raise AssertionError((args, p.returncode, p.stderr, p.stdout[:160]))
    return p.stdout


def position():
    actor = dict(type="Elvish Fighter", at=2002, side=1, hp=5, maxHp=32, moves=5, speed=5, attacks=1,
                 level=1, cost=14, leader=False, statue=False, reach=[3002], defense=[50],
                 alignment=0, resistance=[0], moveCost=[1], weapons=[dict(damage=5, count=2, ranged=False)])
    enemy = dict(actor, at=4002, side=-1, type="Orcish Grunt")
    return dict(protocol=1, id=1, type="decide", budgetMs=1000, model="test.wsnn", side=1, gold=20,
                turn=6, lastTurn=60, campaign=False, fog=True, signpost=0, spawn=1002, tod=0,
                nextTod=25, units=[actor, enemy], tiles=[[1002, 0, 1, 6], [2002, 0, 0, 0],
                [3002, 0, -1, 1], [4002, 0, 0, 0], [5002, 0, -1, 6]],
                roster=[dict(index=1, type="Elvish Scout", cost=18, hp=32, level=1, recall=-1)],
                choice=dict(type="attack", **{"from": 2002}, to=3002, target=4002, weapon=1))


def constant_policy():
    schema = json.loads(invoke("--schema"))
    return dict(format="wesnoth.deep.v1", schema=schema["id"], inputs=schema["inputs"], layers=[
        dict(weights=[[0.] * len(schema["inputs"])], bias=[0.]), dict(weights=[[1.]], bias=[0.])])


class Value(unittest.TestCase):
    def test_capture_changes_value_and_choice(self):
        # A critic whose log odds equal the number of owned villages.
        net = constant_policy()
        fields = ["gold", "time_of_day", "turn_fraction", "own_units", "visible_enemies", "leader_risk",
                  "dusk_next", "threatened_units", "controlled_villages", "enemy_villages", "free_villages",
                  "leader_health", "close_enemies", "home_pressure", "own_army", "visible_army"]
        weight = [0.] * len(fields)
        weight[8] = 16.
        value = dict(format="wesnoth.value.v1", inputs=fields, strength=4., layers=[
            dict(weights=[weight], bias=[0.]), dict(weights=[[1.]], bias=[0.])])
        p = position()
        with tempfile.TemporaryDirectory() as d:
            root = Path(d)
            (root / "models").mkdir()
            path = root / "models" / "test.wsnn"
            path.write_text(json.dumps(net))
            self.assertEqual(json.loads(invoke(board=p, cwd=root))["type"], "end")
            net["value"] = value
            path.write_text(json.dumps(net))
            diag = json.loads(invoke("--evaluate", path, board=p))
            self.assertAlmostEqual(diag["value"], .5)
            self.assertAlmostEqual(diag["rows"][1]["value"], .73105858, places=6)
            self.assertAlmostEqual(diag["rows"][1]["score"], .9242343, places=5)
            self.assertEqual(json.loads(invoke(board=p, cwd=root))["to"], 3002)
            self.assertEqual(json.loads(invoke(board=dict(p, campaign=True), cwd=root))["type"], "end")
            for invalid in (dict(value, inputs=fields[::-1]), dict(value, strength=200),
                            dict(value, format="future"), dict(value, layers=value["layers"][1:])):
                path.write_text(json.dumps(dict(net, value=invalid)))
                invoke(board=p, cwd=root, valid=False)


class Native(unittest.TestCase):
    def test_combat_stops_at_the_first_casualty(self):
        schema = json.loads(invoke("--schema"))
        keys = schema["inputs"]
        self.assertEqual(schema["id"], "wesnoth.action.v4")
        self.assertEqual(len(keys), 224)
        self.assertEqual(len(set(keys)), 224)
        p = position()
        rows = json.loads(invoke("--features", board=p))["rows"]
        self.assertEqual([row["action"]["type"] for row in rows], ["end", "move", "attack"])
        self.assertTrue(all(row["x"][keys.index("rebels")] == 1 for row in rows))
        self.assertTrue(all(abs(f) <= 1 for row in rows for f in row["x"]))
        x = dict(zip(keys, rows[-1]["x"], strict=True))
        # Two alternating 50% strikes each. The first hit ends the duel.
        self.assertEqual(x["line_unit"], 1)
        self.assertEqual(x["vs_line"], 1)
        self.assertAlmostEqual(x["exchange_kill"], .625)
        self.assertAlmostEqual(x["exchange_death"], .3125)
        self.assertAlmostEqual(x["exchange_damage"], 3.125 / 30.)
        self.assertAlmostEqual(x["exchange_reply"], 1.5625 / 30.)
        p["units"][1]["weapons"] = []
        row = json.loads(invoke("--features", board=p))["rows"][-1]
        self.assertAlmostEqual(row["x"][keys.index("exchange_kill")], .75)
        self.assertEqual(row["x"][keys.index("exchange_reply")], 0)

    def test_roles_and_cache_use_the_same_observation(self):
        p = position()
        p["units"][0].update(leader=True, at=1002)
        p["tiles"][1][-1] = 2
        p["choice"] = dict(type="recruit", hire=1, to=2002)
        keys = json.loads(invoke("--schema"))["inputs"]
        rows = json.loads(invoke("--features", board=p))["rows"]
        recruit = rows[1]
        self.assertEqual(recruit["action"], p["choice"])
        self.assertEqual(recruit["x"][keys.index("outrider")], 1)
        with tempfile.TemporaryDirectory() as d:
            src, target = Path(d) / "in.jsonl", Path(d) / "out.bin"
            src.write_text(json.dumps(p)+"\n", "ascii")
            invoke("--pack", src, target)
            raw = target.read_bytes()
        self.assertEqual(struct.unpack_from("<4sIII", raw), (b"WSN4", 224, len(rows), 1))
        for cached, row in zip(struct.iter_unpack("<224f", raw[16:]), rows, strict=True):
            self.assertLess(max(abs(a-b) for a, b in zip(cached, row["x"], strict=True)), 1e-6)


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("exe", type=Path)
    args, rest = parser.parse_known_args()
    exe = args.exe.resolve(strict=True)
    unittest.main(argv=[__file__, *rest])
