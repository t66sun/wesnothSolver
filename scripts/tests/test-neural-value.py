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


class MultiFactionPolicy(unittest.TestCase):
    def test_legacy_policy_can_use_the_same_value_model(self):
        from compose import compose
        actor = dict(format="wesnoth.deep.v1", schema="wesnoth.action.v3", inputs=list(range(160)),
                     layers=[dict(weights=[[.5]*160], bias=[2.]), dict(weights=[[1]], bias=[0.])])
        target = dict(id="wesnoth.action.v4", inputs=list(range(224)))
        model = compose(actor, target)
        self.assertEqual(model["schema"], "wesnoth.action.v4")
        self.assertEqual(model["layers"][0]["weights"][0], [.5]*160 + [0.]*64)
        self.assertEqual(len(actor["layers"][0]["weights"][0]), 160)
        with self.assertRaises(ValueError):
            compose(actor, dict(target, inputs=target["inputs"][::-1]))
        with self.assertRaises(ValueError):
            compose(actor, target, strength=1.)

    def test_fine_tuning_preserves_the_starting_policy_before_updates(self):
        import torch
        from policy import Policy, export
        from imitate import initial_policy
        fields = {"id": "wesnoth.action.v4", "inputs": [str(i) for i in range(224)]}
        with tempfile.TemporaryDirectory() as name:
            checkpoint = Path(name) / "start.wsnn"
            source = Policy([12, 6], inputs=224)
            export(source, checkpoint, fields)
            new = initial_policy(fields, [12, 6], .1, checkpoint)
            x = torch.randn(6, 224)
            torch.testing.assert_close(source.eval()(x), new.eval()(x))
            with self.assertRaises(ValueError):
                initial_policy(fields, [12, 7], .1, checkpoint)
            export(source, checkpoint, fields, {"opening": 1})
            with self.assertRaises(ValueError):
                initial_policy(fields, [12, 6], .1, checkpoint)

    def test_v4_training_roundtrip(self):
        import torch
        from dataset import boards, cache_game, load_game
        from policy import BatchSet, Policy, export, restore
        from reinforce import trajectory
        cells = np.zeros((2, 224), "f")
        cells[0, 0] = 1
        cells[1, 223] = 1
        raw = struct.pack("<4sIII", b"WSN4", 224, 2, 1) + cells.tobytes()
        with tempfile.TemporaryDirectory() as name:
            path = Path(name)
            cache_game(path / "81.npz", boards(raw))
            data = BatchSet(path, torch.device("cpu"), width=224)
            with self.assertRaises(ValueError):
                load_game(path / "81.npz", width=160)
            x, mask, labels = next(data.batches(1))
            self.assertEqual(mask.sum(), 2)
            self.assertEqual(labels.item(), 1)
            self.assertEqual(x[0, 1, 223], 1)
            net = Policy([12, 6], inputs=224).eval()
            schema = {"id": "wesnoth.action.v4", "inputs": [str(i) for i in range(224)]}
            export(net, path / "test.wsnn", schema)
            copy, loaded, _ = restore(path / "test.wsnn")
            self.assertEqual(loaded, schema)
            torch.testing.assert_close(net(x), copy(x))
            with self.assertRaises(ValueError):
                list(boards(b"WSN3" + raw[4:]))
        header = struct.pack("<4sIIIIfffff", b"WSR1", 224, 1, 2, 1, 1., 15., 21., 1., .75)
        step, = trajectory(header + np.pad(cells, ((0, 0), (2, 0))).tobytes())
        np.testing.assert_equal(step.x, cells)
        self.assertEqual(step.pick, 1)


class TemporalCredit(unittest.TestCase):
    def test_outcomes_and_visible_estimates_use_the_players_clock(self):
        from reinforce import temporal_credit
        # Two actions on turn 2, one on turn 4. Changes within a turn are
        # undiscounted. Unit lambda recovers the terminal Monte Carlo return.
        turns = [2, 2, 4]
        values = [.2, -.1, .3]
        a = temporal_credit(turns, values, end=5, outcome=1, gamma=.9, decay=1.)
        np.testing.assert_allclose(a, [.9**3-.2, .9**3+.1, .9-.3], atol=1e-6)
        b = temporal_credit(turns, values, end=5, outcome=-1, gamma=.9, decay=0.)
        np.testing.assert_allclose(b, [-.3, .9**2*.3+.1, -.9-.3], atol=1e-6)
        with self.assertRaises(ValueError):
            temporal_credit([3, 2], [0, 0], end=5, outcome=1)
        with self.assertRaises(ValueError):
            temporal_credit([3], [0], end=2, outcome=1)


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
