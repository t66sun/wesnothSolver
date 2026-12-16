"""Offline advantage-weighted regression over verified PPO batches."""

import argparse
import json
import math
from pathlib import Path

import torch

from matches import digest
from policy import export, restore, setup
from reinforce import masked_log_probs, tensor_batch, training_rows


def weighted_loss(anchor, logp, choice, advantage, beta, penalty):
    """Stay near the starting policy on each recorded action set."""
    if not math.isfinite(beta) or beta <= 0 or not math.isfinite(penalty) or penalty < 0:
        raise ValueError("Invalid advantage temperature or KL penalty")
    weight = (advantage / beta).clamp(-3, 3).softmax(dim=0)
    likelihood = logp.gather(1, choice[:, None]).squeeze(1)
    kl = (anchor.exp() * (anchor - logp)).sum(1).mean()
    return penalty * kl - (weight * likelihood).sum(), kl


@torch.no_grad()
def prepare(folder, pool, schema, reference, device):
    meta = json.loads((folder / "update.json").read_text("utf8"))
    schedule = json.loads((folder / "schedule.json").read_text("utf8"))
    names = {row[0] for row in schedule["games"]}
    if len(names) != 1:
        raise ValueError("One behavior model required per round")
    name = names.pop()
    if Path(name).name != name or Path(name).suffix != ".wsnn" or digest(pool / name) != meta["behavior"]:
        raise ValueError("Missing or incorrect behavior model")
    behavior, inputs, tuning = restore(pool / name)
    if inputs != schema or tuning:
        raise ValueError("Use untuned checkpoints with matching features")
    behavior.to(device)
    examples = list(training_rows(folder, meta["behavior"]))
    if not examples or len(examples) != meta["samples"] or len(schedule["games"]) != meta["games"]:
        raise ValueError("Inconsistent rollout or update counts")
    x, score, extra, mask, temp, pick, adv = tensor_batch(examples, device)
    actual = torch.cat([behavior(v) for v in x.split(512)])
    error = (actual-score).abs().masked_fill(~mask, 0).max().item()
    if not error < .002 or extra.count_nonzero().item():
        raise ValueError("Unexpected behavior preferences or score mismatch")
    logits = torch.cat([reference(v) for v in x.split(512)])
    anchor = masked_log_probs(logits, mask, temp)
    # Cache on the CPU. Only transfer a minibatch at a time on small GPUs.
    tensors = tuple(v.cpu() for v in (x, mask, temp, pick, adv, anchor))
    return tensors, dict(batch=folder.name, model=name, sha=meta["behavior"], games=meta["games"],
                         seed=meta["seed"], samples=len(examples), error=error)


def fit(args):
    device = setup(args.device, args.seed)
    policy, schema, tuning = restore(args.model)
    if tuning or args.epochs < 1 or args.batch < 1:
        raise ValueError("Expected a raw starting policy and positive epoch and batch counts")
    args.output.mkdir(parents=True, exist_ok=False)
    policy.to(device)
    batches, summary, seen = [], [], set()
    for path in args.rounds:
        if path.resolve() in seen:
            raise ValueError("Repeated rollout folder")
        seen.add(path.resolve())
        tensors, stats = prepare(path, args.model.parent, schema, policy, device)
        batches.append(tensors)
        summary.append(stats)
        print(path.parent.name, stats["batch"], stats["model"], stats["samples"], flush=True)
    count = sum(r["samples"] for r in summary)
    options = dict(model=digest(args.model), games=sum(r["games"] for r in summary), samples=count,
                   seed=args.seed, beta=args.beta, penalty=args.penalty, lr=args.lr,
                   batch=args.batch, epochs=args.epochs, inputs=summary)
    (args.output / "config.json").write_text(json.dumps(options, indent=2), encoding="utf8")
    policy.train()
    opt = torch.optim.AdamW(policy.parameters(), lr=args.lr, weight_decay=0.)
    for epoch in range(1, args.epochs+1):
        pieces = [(i, ids) for i, batch in enumerate(batches)
                  for ids in torch.randperm(len(batch[0])).split(args.batch)]
        total = torch.zeros(2, device=device)
        for index in torch.randperm(len(pieces)).tolist():
            i, ids = pieces[index]
            x, mask, temp, choice, adv, anchor = (t[ids].to(device) for t in batches[i])
            opt.zero_grad(set_to_none=True)
            logp = masked_log_probs(policy(x), mask, temp)
            loss, kl = weighted_loss(anchor, logp, choice, adv, args.beta, args.penalty)
            loss.backward()
            torch.nn.utils.clip_grad_norm_(policy.parameters(), .7, error_if_nonfinite=True)
            opt.step()
            total += len(ids) * torch.stack([loss, kl]).detach()
        export(policy, args.output / f"epoch-{epoch:02}.wsnn", schema)
        record = dict(epoch=epoch, loss=float(total[0]/count), mean_step_kl=float(total[1]/count))
        print(record, flush=True)
        with (args.output / "epochs.jsonl").open("a", encoding="ascii") as f:
            print(json.dumps(record), file=f)


if __name__ == "__main__":
    p = argparse.ArgumentParser()
    p.add_argument("model", type=Path)
    p.add_argument("output", type=Path)
    p.add_argument("rounds", type=Path, nargs="+")
    p.add_argument("--epochs", type=int, default=3)
    p.add_argument("--batch", type=int, default=512)
    p.add_argument("--seed", type=int, default=651)
    p.add_argument("--beta", type=float, default=.85)
    p.add_argument("--penalty", type=float, default=1.5)
    p.add_argument("--lr", type=float, default=2.e-5)
    p.add_argument("--device")
    fit(p.parse_args())
