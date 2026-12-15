"""Exercise the board-value trainer and the native scorer on side-visible observations."""
import json
from pathlib import Path
from argparse import Namespace
import struct
import sys
import tempfile
import unittest

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "neural" / "arena"))
from critic import samples, split, train


class OutcomeTest(unittest.TestCase):
    def test_own_turns_get_the_correct_terminal_label(self):
        # Only seat two sampled. The recorder reports a loss from seat two.
        # The played move can vary without changing the current board value.
        with tempfile.TemporaryDirectory() as name:
            root = Path(name)
            folder = root / "11-2"
            folder.mkdir()
            settings = dict(games=[["a.wsnn", "classic", 11, 2]], rollout=dict(both=False))
            (root / "schedule.json").write_text(json.dumps(settings))
            result = dict(model="a.wsnn", opponent="classic", seat=2, seed=11, result="loss",
                          replies=[2, 1], turns=2)
            (root / "results.jsonl").write_text(json.dumps(result))
            raw = struct.pack("<4sI", b"WSR1", 160)
            for turn in (1, 2):
                raw += struct.pack("<IIIfffff", turn, 2, 0, 3., 90., 25., 1., .7)
                rows = np.zeros((2, 162), "f")
                rows[0, 2+1] = rows[1, 2+2] = 1
                rows[:, 2+5] = .125
                rows[:, 2+82] = 3/16
                raw += rows.tobytes()
            (folder / "policy-2.wsrt").write_bytes(raw)
            x, y, seed = samples([root])
            np.testing.assert_equal(seed, [11, 11])
            np.testing.assert_equal(y, [0, 0])
            self.assertEqual(x.shape, (2, 16))
            self.assertEqual(x[0, 0], .125)
            self.assertEqual(x[0, 8], 3/16)
            with self.assertRaises(ValueError):
                samples([root, root])
            (folder / "policy-2.wsrt").write_bytes(raw[:-4])
            with self.assertRaises(ValueError):
                samples([root])

    def test_separate_model_learns_a_visible_advantage(self):
        ids = np.repeat(np.arange(100), 2)
        y = np.tile(np.array([0, 1], "f"), 100)
        x = np.zeros((len(y), 16), "f")
        x[:, 14] = y
        with tempfile.TemporaryDirectory() as name:
            root = Path(name)
            data = root / "turns.npz"
            np.savez(data, x=x, y=y, seeds=ids)
            options = Namespace(output=root / "fit", data=[data], widths=[8], dropout=0., lr=.04,
                                epochs=32, seed=41)
            train(options)
            trained = json.loads((options.output / "critic.json").read_text())
            self.assertEqual(trained["format"], "wesnoth.value.v1")
            self.assertEqual(trained["inputs"][14], "own_army")
            metrics = json.loads((options.output / "metrics.json").read_text())
            self.assertLess(metrics["test"]["brier"], .04)
            self.assertEqual(metrics["test"]["seeds"], 10)
            options.data = [data, data]
            with self.assertRaises(ValueError):
                train(options)

    def test_seed_groups_stay_together(self):
        ids = np.tile(np.arange(500), 2)
        train, valid, test = split(ids)
        self.assertTrue(np.all(train.astype(int) + valid + test == 1))
        for mask in train, valid, test:
            self.assertGreater(mask.sum(), 0)
            self.assertFalse(set(ids[mask]).intersection(ids[~mask]))


if __name__ == "__main__":
    unittest.main()
