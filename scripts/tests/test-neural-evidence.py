"""Recompute Neural Arena results from the published CSVs with the standard library."""
import csv
import hashlib
from itertools import product
from pathlib import Path
from random import Random
import unittest

ROOT = Path(__file__).resolve().parents[2]
ARENA, PPO, SUPERVISED = "Neural Arena", "B10", "Supervised v3"
POINTS = {"win": 1, "draw": .5, "loss": 0}


def games(*names):
    for name in names:
        with (ROOT / "verification" / f"neural-arena-{name}.csv").open(encoding="ascii", newline="") as f:
            yield from csv.DictReader(f)


def interval(scores):
    """A draw is half a point. Preserve seats and use common seeds for differences."""
    rng = Random(2416)
    pairs = [(a + b) / 2 for a, b in zip(scores[::2], scores[1::2], strict=True)]
    estimates = sorted(sum(rng.choices(pairs, k=len(pairs))) / len(pairs) for _ in range(20_000))
    return estimates[500], estimates[19_499]


class Evidence(unittest.TestCase):
    def test_artifact(self):
        model = (ROOT / "neural/models/arena.wsnn").read_bytes()
        self.assertEqual(hashlib.sha256(model).hexdigest(),
                         "19b3df4c71cca525ecef75305dafa5897d9786daf3fd912adcc79a3175060d6c")

    def test_records(self):
        development = list(games("development"))
        evaluation = list(games("games", "controls", "extension", "ppo", "extra-controls", "ppo-other",
                                "transfer", "mixed", "transfer-ppo", "confirmation"))
        self.assertEqual(len(development), 480)
        self.assertEqual(len(evaluation), 618)
        self.assertEqual(sum(int(r["orders"]) for r in evaluation), 104029)
        self.assertLess(max(int(r["seed"]) for r in development), min(int(r["seed"]) for r in evaluation))
        rows = development + evaluation
        self.assertEqual(len({r["log_sha256"] for r in rows}), len(rows))
        for r in rows:
            self.assertRegex(r["log_sha256"], r"^[0-9a-f]{64}$")
            self.assertGreater(int(r["orders"]), 0)
            self.assertEqual((r["overruns"], r["skipped"]), ("0", "0"))
            self.assertIn(r["outcome"], ("victory", "defeat") if r["panel"] in {"DW", "HTTT"} else POINTS)
            for field, cap in (("first_ms", 10000), ("turn_ms", 5000), ("regular_ms", 1000)):
                self.assertTrue(0 <= int(r[field]) <= cap, r)

    def paired(self, rows, start, pairs):
        ordered = sorted(rows, key=lambda r: (int(r["seed"]), int(r["seat"])))
        self.assertEqual([(int(r["seed"]), int(r["seat"])) for r in ordered],
                         list(product(range(start, start + pairs), (1, 2))))
        self.assertEqual(len({r["leader"] for r in ordered}), 1)
        return [POINTS[r["outcome"]] for r in ordered]

    def test_mirrors(self):
        duels = [r for r in games("games", "controls", "extension", "ppo", "extra-controls")
                 if r["opponent"] == "Classic"]
        self.assertEqual({r["leader"] for r in duels}, {"Revenant"})
        scores = {}
        for model, record in ((ARENA, (44, 55, 1)), (PPO, (49, 50, 1)), (SUPERVISED, (35, 61, 4)),
                              ("Neural Hamlets v2", (1, 39, 0))):
            rows = [r for r in duels if r["engine"] == model]
            vals = self.paired(rows, 51001, sum(record) // 2)
            self.assertEqual((vals.count(1), vals.count(0), vals.count(.5)), record)
            scores[model] = vals
        self.assertEqual(interval(scores[ARENA]), (.345, .545))
        self.assertEqual(interval(scores[PPO]), (.4, .595))
        for a, b, limits in [(PPO, SUPERVISED, (-.015, .26)), (ARENA, PPO, (-.19, .095))]:
            self.assertEqual(interval([x - y for x, y in zip(scores[a], scores[b], strict=True)]), limits)

    def test_confirmation(self):
        rows = list(games("confirmation"))
        self.assertEqual({(r["engine"], r["opponent"], r["leader"]) for r in rows},
                         {(PPO, "Classic", "Revenant")})
        scores = self.paired(rows, 55001, 8)
        self.assertEqual((scores.count(1), scores.count(0), scores.count(.5)), (6, 9, 1))
        original = [r for r in games("ppo", "extra-controls") if r["engine"] == PPO]
        combined = self.paired(original, 51001, 50) + scores
        self.assertEqual(sum(combined), 56)
        self.assertEqual(interval(combined), (45.5 / 116, 66.5 / 116))

    def test_other_controls(self):
        controls = list(games("games", "ppo-other"))
        for panel, first, count, wins in (("Fixed default", 52011, 8, (8, 7, 7)),
                                           ("Default CLI", 52001, 8, (7, 8, 6)),
                                           ("DW", 53001, 5, (0, 1, 0)),
                                           ("HTTT", 53001, 5, (4, 5, 5))):
            for engine, expected in zip((ARENA, PPO, "Classic"), wins, strict=True):
                rows = [r for r in controls if r["engine"] == engine and r["panel"] == panel]
                self.assertEqual(len(rows), count)
                self.assertEqual(sum(r["outcome"] in {"win", "victory"} for r in rows), expected)
                if panel in {"DW", "HTTT"}:
                    self.assertEqual({int(r["seed"]) for r in rows}, set(range(first, first + 5)))
                    self.assertEqual({r["opponent"] for r in rows}, {"NIGHTMARE" if panel == "DW" else "HARD"})
                else:
                    self.assertEqual({(int(r["seed"]), int(r["seat"])) for r in rows},
                                     set(product(range(first, first + 4), (1, 2))))
                    if panel == "Fixed default":
                        self.assertEqual({r["leader"] for r in rows}, {"Revenant"})

    def test_factions(self):
        for name, engine, start in (("mixed", ARENA, 54101), ("mixed", "Classic", 54101),
                                    ("transfer", ARENA, 54001), ("transfer-ppo", PPO, 54001)):
            rows = [r for r in games(name) if r["engine"] == engine]
            factions = {"Drakes", "Knalgan Alliance", "Loyalists", "Northerners", "Rebels"}
            if engine != PPO:
                factions.add("Dunefolk")
            self.assertEqual({r["panel"] for r in rows}, factions)
            target = {("mixed", ARENA): 38, ("mixed", "Classic"): 39, ("transfer", ARENA): 16,
                      ("transfer-ppo", PPO): 13}
            self.assertEqual(sum(r["outcome"] == "win" for r in rows if r["panel"] != "Dunefolk"),
                             target[name, engine])
            for faction in factions:
                group = [r for r in rows if r["panel"] == faction]
                self.paired(group, start, 4)
                if faction == "Dunefolk" and (name == "transfer" or engine == "Classic"):
                    key = "opponent_hires_with_callback" if name == "transfer" else "hires_with_callback"
                    self.assertTrue(all(r[key] == "0" for r in group))


if __name__ == "__main__":
    unittest.main()
