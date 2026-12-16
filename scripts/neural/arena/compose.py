"""Combine a checked v3 or v4 actor with an optional, independently trained critic."""
import argparse
from copy import deepcopy
import json
from pathlib import Path
import subprocess


def compose(actor, target, critic=None, strength=0.):
    model = deepcopy(actor)
    fields = model["inputs"]
    expected = {"wesnoth.action.v3": 160, "wesnoth.action.v4": 224}
    if (target["id"] != "wesnoth.action.v4" or len(target["inputs"]) != 224
            or model["format"] != "wesnoth.deep.v1" or len(fields) != expected.get(model["schema"])
            or fields != target["inputs"][:len(fields)]):
        raise ValueError("Incompatible actor or feature order")
    for row in model["layers"][0]["weights"]:
        if len(row) != len(fields):
            raise ValueError("Mismatched first layer")
        # Zero coefficients preserve every v3 logit in the wider provider.
        row.extend([0.] * (224-len(fields)))
    model.update(inputs=target["inputs"], schema=target["id"])
    model.pop("value", None)
    if not 0 <= strength <= 32 or (strength and critic is None):
        raise ValueError("A valid strength and a critic are required for a value adjustment")
    if critic is not None:
        columns = [5, 6, 7, 9, 10, 69, 74, 80, 82, 83, 84, 85, 86, 87, 88, 89]
        if (critic["format"] != "wesnoth.value.v1" or
                critic["inputs"] != [target["inputs"][i] for i in columns]):
            raise ValueError("Incompatible value model")
        model["value"] = dict(critic, strength=strength)
    return model


def write(path, model):
    text = json.dumps(model, separators=(",", ":"), allow_nan=False).replace("],[", "],\n[")+"\n"
    if len(text) > 4*1024*1024:
        raise ValueError("Combined model exceeds the 4 MiB provider limit")
    with path.open("x", encoding="ascii", newline="\n") as out:
        out.write(text)


if __name__ == "__main__":
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("exe", type=Path)
    p.add_argument("actor", type=Path)
    p.add_argument("output", type=Path)
    p.add_argument("--critic", type=Path, help="Omit to export the actor alone")
    p.add_argument("--strength", type=float, default=0.)
    args = p.parse_args()
    schema = json.loads(subprocess.check_output([args.exe, "--schema"], timeout=20))
    critic = json.loads(args.critic.read_text("ascii")) if args.critic else None
    trained = json.loads(args.actor.read_text("ascii"))
    write(args.output, compose(trained, schema, critic, args.strength))
