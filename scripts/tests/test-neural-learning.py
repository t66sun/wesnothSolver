"""Small offline tests for the GPU trainer, also runnable on a CPU."""

from pathlib import Path
import struct
import sys
import tempfile
import unittest

import numpy as np
import torch

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "neural" / "arena"))
from dataset import boards, subset, cache_game, load_game
from policy import Policy, export, restore, BatchSet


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
    def test_checkpoint_and_masks(self):
        torch.manual_seed(45)
        net = Policy([11, 12, 9])
        v = torch.randn(4, 11, 160)
        with tempfile.TemporaryDirectory() as tmp:
            path = Path(tmp) / "model.wsnn"
            schema = {"id": "wesnoth.action.v3", "inputs": [str(i) for i in range(160)]}
            export(net, path, schema, {"village": 1.25})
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


if __name__ == "__main__":
    unittest.main()
