"""Alternate logged self-play, frozen opponents and clipped policy updates."""
import argparse
from pathlib import Path
import re

from matches import Arena, match_args, options
from reinforce import update


def run(args):
    arena = Arena(args.arena, mix=args.mix)
    args.output.mkdir(parents=True, exist_ok=False)
    if not re.fullmatch(r"[\w-]+", args.prefix):
        raise ValueError("Invalid checkpoint prefix")
    previous = args.model
    anchor = args.anchor or previous
    for r in range(args.rounds):
        directory = args.output / f"round-{r+1:02}"
        selfplay = args.both or (args.alternate and r % 2 == 0)
        opponent = previous if selfplay else args.opponent
        checkpoint = f"{args.prefix}-{r+1:02}.wsnn"
        output = arena.models / checkpoint
        if output.exists():
            raise FileExistsError(output)
        first = args.seed + r * args.pairs
        games = [(previous, opponent, seed, side)
                 for seed in range(first, first+args.pairs) for side in (1, 2)]
        print(f"Round {r+1}/{args.rounds}, {previous} vs {opponent}", flush=True)
        arena.series(directory, games, args.jobs, args.turns, dict(options(args), both=selfplay))
        update(arena.models / previous, arena.models / anchor, directory, output,
               seed=first, lr=args.lr, epochs=args.epochs, kl_limit=args.kl_limit,
               anchor_weight=args.anchor_weight, entropy=args.entropy, critic=args.critic,
               decay=args.decay, value_mix=args.value_mix)
        previous = checkpoint
    print(f"Saved {previous}", flush=True)


if __name__ == "__main__":
    p = argparse.ArgumentParser()
    match_args(p)
    p.add_argument("--prefix", required=True)
    p.add_argument("--anchor")
    p.add_argument("--rounds", type=int, default=4)
    p.add_argument("--epochs", type=int, default=5)
    p.add_argument("--lr", type=float, default=1.8e-5)
    p.add_argument("--kl-limit", type=float, default=.012)
    p.add_argument("--anchor-weight", type=float, default=.05)
    p.add_argument("--entropy", type=float, default=.003)
    p.add_argument("--alternate", action="store_true")
    p.add_argument("--critic", type=Path, help="Frozen side-visible critic for temporal credit")
    p.add_argument("--decay", type=float, default=.8, help="Trace decay per turn")
    p.add_argument("--value-mix", type=float, default=.6, help="Weight on normalized temporal advantages")
    run(p.parse_args())
