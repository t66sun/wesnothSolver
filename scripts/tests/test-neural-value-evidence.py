"""Check the published Neural Value panels with the Python standard library."""
from collections import Counter
import csv
import hashlib
from itertools import combinations, product
import json
from pathlib import Path
from random import Random
import unittest

ROOT = Path(__file__).resolve().parents[2]
PPO, VALUE = "ppo.wsnn", "value.wsnn"
POINTS = {"win": 1., "loss": 0., "draw": .5}
FACTIONS = ("Undead", "Loyalists", "Drakes", "Rebels", "Northerners", "Knalgan Alliance")
LEADERS = dict(zip(FACTIONS, ("Revenant", "Lieutenant", "Drake Flare", "Elvish Captain",
                             "Orcish Warrior", "Dwarvish Steelclad"), strict=True))


def load(name):
    with (ROOT / "verification" / f"neural-value-{name}.csv").open(encoding="ascii", newline="") as f:
        return list(csv.DictReader(f))


class Evidence(unittest.TestCase):
    def test_checkpoint(self):
        raw = (ROOT / "neural/models/value.wsnn").read_bytes()
        self.assertEqual(hashlib.sha256(raw).hexdigest(),
                         "7ebd7e79a9332b18b4167a4058d7a979acf4d2618d51a807050e7f5b0e6aa78a")
        model = json.loads(raw)
        self.assertEqual(model["schema"], "wesnoth.action.v4")
        self.assertEqual(model["value"]["strength"], 12)
        for net, widths in ((model, [224, 192, 128, 64, 32, 1]), (model["value"], [16, 48, 24, 1])):
            self.assertEqual(len(net["inputs"]), widths[0])
            for layer, n, m in zip(net["layers"], widths[:-1], widths[1:], strict=True):
                self.assertEqual(len(layer["bias"]), m)
                self.assertEqual([len(w) for w in layer["weights"]], [n]*m)

    def test_clocks_and_logs(self):
        rows = load("games") + load("campaigns")
        self.assertEqual(len(rows), 146)
        self.assertEqual(len({r["log_sha256"] for r in rows}), len(rows))
        for r in rows:
            self.assertRegex(r["log_sha256"], r"^[a-f0-9]{64}$")
            self.assertGreater(int(r["orders"]), 0)
            for key, budget in (("max_open_ms", 10000), ("max_turn_ms", 5000), ("max_step_ms", 1000)):
                self.assertTrue(0 < int(r[key]) <= budget)

    def test_duels(self):
        games = load("games")
        self.assertEqual(len(games), 126)
        panels = [
            ("prior", PPO, "classic", 90000, 18, (13, 22, 1)),
            ("candidate", VALUE, "classic", 90000, 18, (12, 24, 0)),
            ("duel", VALUE, "old0.wsnn", 90300, 12, (10, 14, 0)),
            ("duelCross", VALUE, "old0.wsnn", 90450, 15, (14, 16, 0)),
        ]
        scores = {}
        for panel, actor, opponent, start, count, totals in panels:
            rows = [r for r in games if r["panel"] == panel]
            seeds = range(start, start+count)
            self.assertCountEqual([(int(r["seed"]), int(r["seat"])) for r in rows], product(seeds, (1, 2)))
            self.assertEqual(tuple(sum(r["result"] == result for r in rows) for result in POINTS), totals)
            scores[panel] = Counter()
            for r in rows:
                self.assertEqual((r["actor"], r["opponent"]), (actor, opponent))
                seed = int(r["seed"])
                scores[panel][seed] += POINTS[r["result"]] / 2
                if panel == "duelCross":
                    pair = list(combinations(FACTIONS, 2))[seed-start]
                    if r["seat"] == "2":
                        pair = pair[::-1]
                else:
                    pair = (FACTIONS[seed % len(FACTIONS)],)*2
                self.assertEqual((r["faction"], r["opponent_faction"]), pair)
                self.assertEqual((r["leader"], r["opponent_leader"]), tuple(LEADERS[f] for f in pair))
        delta = [scores["candidate"][s] - scores["prior"][s] for s in range(90000, 90018)]
        rng = Random(2416)
        draws = sorted(sum(rng.choices(delta, k=len(delta))) / len(delta) for _ in range(20000))
        print(f"Matched score difference {sum(delta)/len(delta):+.1%}, "
              f"paired bootstrap interval [{draws[500]:+.1%}, {draws[19499]:+.1%}]")

    def test_campaigns(self):
        rows = load("campaigns")
        expected = {(PPO, "HTTT"): 2, (VALUE, "HTTT"): 5, (PPO, "DW"): 0, (VALUE, "DW"): 1}
        self.assertEqual(len(rows), 20)
        for key, wins in expected.items():
            group = [r for r in rows if (r["actor"], r["scenario"]) == key]
            self.assertCountEqual([int(r["seed"]) for r in group], range(90601, 90606))
            self.assertEqual(sum(r["result"] == "victory" for r in group), wins)
            for r in group:
                self.assertEqual(r["difficulty"], "HARD" if key[1] == "HTTT" else "NIGHTMARE")
                self.assertEqual((r["skipped"], r["timeouts"]), ("0", "0"))
        losses = [r["deaths"] for r in rows if r["actor"] == VALUE and r["result"] == "defeat"]
        self.assertEqual(Counter(losses), {"Kai Krellis": 2, "Cylanna": 2})


if __name__ == "__main__":
    unittest.main()
