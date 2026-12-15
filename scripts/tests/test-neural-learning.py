"""Small offline tests for the GPU trainer, also runnable on a CPU."""

from pathlib import Path
import struct
import json
import sys
import tempfile
import unittest

import numpy as np
import torch

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "neural" / "arena"))
from dataset import boards, subset, cache_game, load_game
from calibrate import calibrate
from adapt import augment, gates, step_direction
from policy import Policy, export, restore, BatchSet
from replay import credit, blend
from reinforce import trajectory, advantages, returns, masked_log_probs, scoreboard


class DataTest(unittest.TestCase):
    def test_unpack_and_sample(self):
        x = np.zeros((440, 160), dtype=np.float32)
        x[:, 1] = 1
        x[0, :2] = (1, 0)
        x[1, 1:3] = (0, 1)
        x[130, 20] = 1
        x[2, 117] = .99
        x[439, 104] = 1
        raw = struct.pack("<4sIII", b"WSN3", 160, len(x), 439) + x.tobytes()
        ((features, y),) = boards(raw)
        np.testing.assert_equal(features, x)
        sampled, label = subset(features, y, 64, np.random.default_rng(5))
        self.assertEqual(len(sampled), 64)
        for ix in (0, 1, 2, 130, 439):
            self.assertTrue(any(np.array_equal(row, x[ix]) for row in sampled))
        self.assertEqual(sampled[label, 104], 1)
        for truncated in (raw[:-1], raw[:8], raw[:12], b"WSN2" + raw[4:]):
            with self.assertRaises(ValueError):
                list(boards(truncated))

    def test_cache_roundtrip(self):
        rng = np.random.default_rng(271)
        x = rng.uniform(-1, 1, (32, 160)).astype("f")
        with tempfile.TemporaryDirectory() as tmp:
            path = Path(tmp) / "test.npz"
            cache_game(path, [(x, 0), (x[:3], 2)])
            features, sizes, labels = load_game(path)
            self.assertEqual(list(labels), [0, 2])
            self.assertEqual(list(sizes), [32, 3])
            np.testing.assert_allclose(features[:32].astype("f") / 127., x, atol=.004)


class PolicyTest(unittest.TestCase):
    def test_residual_channels(self):
        torch.manual_seed(11)
        x = torch.randn(64, 160)
        keys = [f"x{i}" for i in range(160)]
        schema = dict(id="wesnoth.action.v3", inputs=keys)
        terms = [dict(name="offense", bias=-.5, weights={"x3": 1., "x4": -.25}, gain=.7),
                 dict(name="retreat", bias=.1, weights={"x1": .4}, gain=-2.25)]
        expected = (.7 * (x[:, 3] - .25*x[:, 4] - .5).relu()
                    - 2.25 * (.4*x[:, 1] + .1).relu())
        with tempfile.TemporaryDirectory() as tmp:
            path = Path(tmp) / "model.wsnn"
            for widths in ([8], [16, 8, 4], [32, 8, 4, 4, 2]):
                base = Policy(widths).eval()
                export(base, path, schema)
                data = json.loads(path.read_text())
                g = gates(data["inputs"], terms, x.numpy())
                np.testing.assert_allclose(g @ [.7, -2.25], expected.numpy(), atol=5e-6)
                augment(data, terms)
                path.write_text(json.dumps(data), encoding="ascii")
                changed, _, _ = restore(path)
                torch.testing.assert_close(changed(x) - base(x), expected, atol=1e-5, rtol=1e-5)
        # A positive advantage with an informative feature should increase its weight.
        direction = step_direction(np.array([[2., 0.], [0., 1.]]), np.array([1., -1.]), .005)
        self.assertGreater(direction[0], 0)
        self.assertLess(direction[1], 0)
        self.assertLessEqual(float(direction @ np.diag([2., 1.]) @ direction), .01001)

    def test_recover_ppo_from_deployment(self):
        from adapt import remove_preferences
        import hashlib
        package = Path(__file__).resolve().parents[2]
        source = package / "neural" / "models" / "arena.wsnn"
        recipe = package / "scripts" / "neural" / "arena" / "lanes.json"
        net = json.loads(source.read_text("ascii"))
        terms = json.loads(recipe.read_text("utf8"))
        base = remove_preferences(net, terms)
        self.assertEqual(base["tuning"], net["tuning"])
        text = json.dumps(base, separators=(",", ":"), allow_nan=False).replace("],[", "],\n[") + "\n"
        self.assertEqual(hashlib.sha256(text.encode("ascii")).hexdigest(),
                         "6b4f2dbd3e10e962d4ae6fa5af9b719e7be8c38b17de8242229eb31ceb00a0b3")
        with self.assertRaises(ValueError):
            remove_preferences(base, terms)
        with self.assertRaises(ValueError):
            remove_preferences(net, terms[::-1])
        net["layers"][1]["weights"][0][-1] = .01
        with self.assertRaises(ValueError):
            remove_preferences(net, terms)

    def test_outcome_credit_and_blend(self):
        record = "RESULT win seed=611 side=1 turns=12 orders=2:2 maxMs=80:90"
        with tempfile.TemporaryDirectory() as tmp:
            path = Path(tmp)
            (path / "game.log").write_text(record+"\n")
            (path / "choices.jsonl").write_text("\n".join(
                json.dumps(dict(side=s, turn=t)) for t in (1, 12) for s in (1, 2)))
            weights = credit(path, 611, 4, 1.2)
            np.testing.assert_allclose(weights[[0, 2]] * weights[[1, 3]], 1., rtol=1e-6)
            self.assertGreater(weights[2], weights[0])
            self.assertGreater(weights[0], 1)
            with self.assertRaises(ValueError):
                credit(path, 612, 4, .5)
            with self.assertRaises(ValueError):
                credit(path, 611, 5, .5)
            (path / "game.log").write_text(record.replace("win", "draw"))
            np.testing.assert_equal(credit(path, 611, 4, 1.2), np.ones(4))
            a, b = Policy([12, 7, 5]), Policy([8, 6, 4])
            x = torch.randn(40, 160)
            joined = blend(a, b, .35)
            torch.testing.assert_close(joined(x), a(x)*.65 + b(x)*.35, rtol=1e-5, atol=1e-6)
            with self.assertRaises(ValueError):
                blend(a, Policy([8, 4]), .1)

    def test_checkpoint_and_masks(self):
        torch.manual_seed(45)
        net = Policy([11, 12, 9])
        v = torch.randn(4, 11, 160)
        with tempfile.TemporaryDirectory() as tmp:
            path = Path(tmp) / "model.wsnn"
            schema = {"id": "wesnoth.action.v3", "inputs": [str(i) for i in range(160)]}
            export(net, path, schema, {"village": 1.25})
            tuned = Path(tmp) / "tuned.wsnn"
            calibrate(path, tuned, {"attack": 1., "village": 1.3})
            for file in (path, tuned):
                self.assertEqual(json.loads(file.read_text())["layers"], json.loads(path.read_text())["layers"])
            self.assertEqual(restore(tuned)[2], {"attack": 1., "village": 1.3})
            with self.assertRaises(FileExistsError):
                calibrate(path, tuned, {"attack": 2.})
            with self.assertRaises(ValueError):
                calibrate(path, tuned, {"leader": float("nan")})
            copy, actual, tuning = restore(path)
            self.assertEqual(actual, schema)
            self.assertEqual(tuning["village"], 1.25)
            torch.testing.assert_close(copy(v), net(v), atol=1e-6, rtol=1e-5)
            x = np.random.default_rng(5).uniform(-1, 1, (7, 160)).astype("f")
            cache_game(Path(tmp) / "1.npz", [(x, 4), (x[:2], 1)])
            data = BatchSet(Path(tmp), "cpu")
            ((features, mask, y),) = data.batches(64, shuffle=False)
            labels = sorted((int(m.sum()), int(label)) for m, label in zip(mask, y))
            self.assertEqual(labels, [(2, 1), (7, 4)])
            self.assertEqual(int(mask.sum()), 9)
            self.assertEqual(features.shape[-1], 160)


class ReinforcementTest(unittest.TestCase):
    def test_advantage_weighted_policy(self):
        from awr import weighted_loss
        # Mirrored examples with collateral padding and opposite advantages.
        valid = torch.tensor([[1, 1, 0], [1, 1, 0]], dtype=torch.bool)
        logits = torch.tensor([[0., 0., 1e4], [0., 0., 1e4]], requires_grad=True)
        start = masked_log_probs(logits.detach(), valid, 1.)
        selected = torch.tensor([0, 1])
        adv = torch.tensor([1., -1.])
        loss, divergence = weighted_loss(start, masked_log_probs(logits, valid, 1.), selected, adv, 1., 2.)
        self.assertEqual(float(divergence.detach()), 0.)
        self.assertTrue(torch.isfinite(loss))
        loss.backward()
        self.assertEqual(float(logits.grad[:, 2].abs().max()), 0.)
        self.assertGreater(float(logits.grad[:, 1].sum()), 0.)
        self.assertAlmostEqual(float(-logits.grad[0, 0]/logits.grad[1, 0]), float(np.exp(2)), places=4)
        shifted = masked_log_probs(logits + torch.tensor([.2, 1., 0.]), valid, 1.)
        unguarded, kl = weighted_loss(start, shifted, selected, adv, 1., 0.)
        protected, _ = weighted_loss(start, shifted, selected, adv, 1., 1.)
        self.assertGreater(float(kl.detach()), 0.)
        torch.testing.assert_close(protected, unguarded+kl)
        with self.assertRaises(ValueError):
            weighted_loss(start, shifted, selected, adv, 0., 1.)

    def test_reader_and_probabilities(self):
        x = np.zeros((2, 162), "f")
        x[:, 1] = [2, 1]
        raw = struct.pack("<4sIIIIfffff", b"WSR1", 160, 4, 2, 1, 5., 87., 9., .8, .7) + x.tobytes()
        (step,) = trajectory(raw)
        self.assertEqual((step.turn, step.pick, step.x.shape), (4, 1, (2, 160)))
        np.testing.assert_equal(step.logits, [2, 1])
        for bad in (raw[:-1], b"BAD!" + raw[4:], raw[:23]):
            with self.assertRaises(ValueError):
                list(trajectory(bad))
        logits = torch.tensor([[1., 0., 1000.]])
        lp = masked_log_probs(logits, torch.tensor([[True, True, False]]), torch.tensor([[.5]]))
        torch.testing.assert_close(lp.exp(), torch.tensor([[.8807971, .11920292, 0.]]))
        self.assertTrue(torch.isfinite(lp).all())

    def test_post_game_scoreboard(self):
        # Both seats see zero opponent units at spawn. Only each seat's own
        # report should count when we compute a training reward after play.
        log = """WD1 WD> 10000
WD# turn=1 units=1:0 villages=0:0 gold=100 leader=Revenant:- sides=2 fog=true
WD2 WD> 10000
WD# turn=1 units=1:0 villages=0:0 gold=100 leader=Revenant:- sides=2 fog=true
WD1 WD> 5000
WD# turn=2 units=7:0 villages=3:0 gold=4 leader=Revenant:- sides=2 fog=true
WD2 WD> 5000
WD# turn=2 units=6:0 villages=2:0 gold=2 leader=Revenant:- sides=2 fog=true
WD1 WD> 5000
WD# turn=3 units=8:1 villages=4:0 gold=8 leader=Revenant:- sides=2 fog=true"""
        a = scoreboard(log, 1, 3)
        self.assertEqual(a[0], 0)
        self.assertGreater(a[1], 0)
        self.assertEqual(a[1], a[2])
        np.testing.assert_allclose(a, -scoreboard(log, 2, 3))
        with self.assertRaises(ValueError):
            scoreboard("no frames", 1, 4)

    def test_credit_and_baseline(self):
        flat = np.zeros(5)
        win = returns(flat, 1)
        loss = returns(flat, -1)
        np.testing.assert_allclose(win, -loss)
        self.assertGreater(win[-1], win[0])
        self.assertGreater(win[0], 0)
        self.assertEqual(returns(flat, 0).sum(), 0)
        self.assertGreater(returns(np.arange(5) * .07, 0)[0], 0)
        x = np.zeros((20, 12))
        adv = advantages(x, np.tile([1., -1.], 10), np.arange(20) // 2)
        self.assertGreater(adv[0], 0)
        self.assertLess(adv[1], 0)
        self.assertAlmostEqual(float(adv.mean()), 0, places=5)


if __name__ == "__main__":
    unittest.main()
