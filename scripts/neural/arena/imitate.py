"""Train a deep scorer using a masked, per-decision cross-entropy objective."""
import argparse
import json
import math
from pathlib import Path
import time

import torch
from torch.nn import functional as F

from policy import Policy, export, schema_from, BatchSet, setup, restore
from matches import digest
from replay import reweight


@torch.no_grad()
def evaluate(model, data):
    model.eval()
    stats = torch.zeros((4, 6), device=data.x.device)
    for x, mask, y in data.batches(128, shuffle=False):
        scores = model(x).masked_fill(~mask, -torch.inf)
        ii = torch.arange(len(y), device=y.device)
        kind = x[ii, y, :5].argmax(-1)
        pred = scores.argmax(-1)
        best = x[ii, pred, :5].argmax(-1)
        loss = F.cross_entropy(scores, y, reduction="none")
        top = (scores > scores[ii, y, None]).sum(1)
        group = torch.stack([torch.ones_like(loss), loss, pred == y, top < 5, best == kind,
                             1 / (1 + top)], dim=1)
        stats.index_add_(0, kind.clamp(max=3), group)
    row = stats.sum(0)
    result = dict(zip(("loss", "top1", "top5", "kind", "mrr"), (row[1:] / row[0]).tolist()))
    result["positions"] = int(row[0])
    result["byKind"] = {k: [int(s[0]), round(s[2]/max(1, s[0]), 4), round(s[4]/max(1, s[0]), 4)]
                        for k, s in zip(("end", "move", "attack", "hire"), stats.tolist())}
    return result


def initial_policy(schema, widths, dropout, start=None):
    model = Policy(widths, dropout, inputs=len(schema["inputs"]))
    if start is not None:
        old, original, tuning = restore(start)
        if original != schema or tuning or list(widths) != [layer.out_features for layer in old.linear()[:-1]]:
            raise ValueError("Fine tuning needs a raw actor with matching inputs and hidden widths")
        model.load_state_dict(old.state_dict())
    return model


def train(args):
    device = setup(args.device, args.seed)
    args.output.mkdir(parents=True, exist_ok=False)
    schema = schema_from(args.exe)
    start = time.monotonic()
    width = len(schema["inputs"])
    train_set = BatchSet(args.cache / "train", device, args.max_seed, width=width)
    valid = BatchSet(args.cache / "valid", device, args.validation_limit, width=width)
    weighted = reweight(train_set, args.replays, args.credit) if args.replays else []
    if set(train_set.seeds) & set(valid.seeds):
        raise ValueError("Training/validation overlap")
    model = initial_policy(schema, args.widths, args.dropout, args.start).to(device)
    parameters = sum(p.numel() for p in model.parameters())
    options = dict(vars(args), parameters=parameters, train_seeds=train_set.seeds, valid_seeds=valid.seeds,
                   start_sha256=digest(args.start) if args.start else None,
                   outcome_weighted=weighted,
                   positions=len(train_set.n), rows=len(train_set.x), torch=torch.__version__, hardware=str(device))
    (args.output / "config.json").write_text(json.dumps(options, default=str, indent=2), encoding="utf8")
    print(f"{device} {parameters} parameters, {len(train_set.n)} decisions, {len(train_set.x)} options, "
          f"{len(valid.n)} validation decisions, {len(valid.x)} exhaustive alternatives", flush=True)
    opt = torch.optim.AdamW(model.parameters(), lr=args.lr, weight_decay=args.decay)
    sched = torch.optim.lr_scheduler.CosineAnnealingLR(opt, args.epochs, eta_min=args.lr * .06)
    amp = device.type == "cuda" and torch.cuda.is_bf16_supported() and not args.fp32
    best, saved = math.inf, 0
    weights = torch.tensor(args.kind_weight, device=device)
    for epoch in range(1, args.epochs+1):
        model.train()
        total = torch.zeros((), device=device)
        for x, mask, y, *credit in train_set.batches(args.batch):
            opt.zero_grad(set_to_none=True)
            with torch.autocast(device_type=device.type, dtype=torch.bfloat16, enabled=amp):
                logits = model(x)
            score = logits.float().masked_fill(~mask, -torch.inf)
            label = x[torch.arange(len(y), device=device), y, :5].argmax(-1).clamp(max=3)
            loss = F.cross_entropy(score, y, reduction="none")
            objective = (loss * weights[label] * (credit[0] if credit else 1.)).mean()
            objective.backward()
            torch.nn.utils.clip_grad_norm_(model.parameters(), 3., error_if_nonfinite=True)
            opt.step()
            total += loss.detach().sum()
        sched.step()
        metrics = evaluate(model, valid)
        metrics.update(epoch=epoch, train=float(total) / len(train_set.n), seconds=round(time.monotonic()-start, 1))
        if not math.isfinite(metrics["loss"]):
            raise FloatingPointError("Nonfinite validation loss")
        if metrics["loss"] < best:
            best, saved = metrics["loss"], epoch
            export(model, args.output / "best.wsnn", schema)
        with (args.output / "epochs.jsonl").open("a") as f:
            print(json.dumps(metrics), file=f)
        print(("{epoch:02d} train={train:.4f} valid={loss:.4f} acc={top1:.3f} kind={kind:.3f} "
               "top5={top5:.3f} {seconds:.1f}s").format(**metrics), flush=True)
        if epoch - saved >= args.patience:
            break
    print(f"Selected epoch {saved}, loss={best:.4f}", flush=True)


if __name__ == "__main__":
    p = argparse.ArgumentParser()
    p.add_argument("exe", type=Path)
    p.add_argument("cache", type=Path)
    p.add_argument("output", type=Path)
    p.add_argument("--widths", type=int, nargs="+", default=[128, 96, 48])
    p.add_argument("--start", type=Path, help="Continue a compatible raw actor at a new learning rate")
    p.add_argument("--epochs", type=int, default=32)
    p.add_argument("--patience", type=int, default=8)
    p.add_argument("--batch", type=int, default=96)
    p.add_argument("--seed", type=int, default=733)
    p.add_argument("--max-seed", type=int)
    p.add_argument("--validation-limit", type=int)
    p.add_argument("--replays", type=Path, nargs="+")
    p.add_argument("--credit", type=float, default=1.)
    p.add_argument("--kind-weight", type=float, nargs=4, default=[1., 1., 1., 1.])
    p.add_argument("--lr", type=float, default=.002)
    p.add_argument("--decay", type=float, default=.012)
    p.add_argument("--dropout", type=float, default=.015)
    p.add_argument("--device")
    p.add_argument("--fp32", action="store_true")
    train(p.parse_args())
