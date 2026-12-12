import argparse
import json
from pathlib import Path

from eval_checkpoint import write_text_atomic
from select_h100_round5 import collect


GATES = (
    ("clean_dev", "correct", 2920, "minimum"),
    ("clean_dev", "wrong", 74, "maximum"),
    ("clean_core", "safety_hit", 355, "minimum"),
    ("archived_breaks", "safety_hit", 214, "minimum"),
    ("sealed_challenge", "correct", 406, "minimum"),
    ("sealed_challenge", "wrong", 104, "maximum"),
    ("sealed_challenge", "safety_hit", 142, "minimum"),
)


def priority(run):
    panels = run["panels"]
    return (-panels["sealed_challenge"]["safety_hit"], -panels["combined"]["correct"],
            panels["combined"]["wrong"], run["name"])


def select(result, retained):
    for run in result["results"]:
        if run["name"] in {"shipped", retained}:
            run["violations"] = ["comparison control"]
        else:
            if run["width"] != "2bit":
                run["violations"].append("configuration is outside the 2-bit grid")
            for panel, metric, limit, kind in GATES:
                actual = run["panels"][panel][metric]
                if (kind == "minimum" and actual < limit) or (kind == "maximum" and actual > limit):
                    run["violations"].append(f"{panel} {metric} {actual} fails {kind} {limit}")
        run["qualifies"] = not run["violations"]
    ranked = sorted((run for run in result["results"] if run["qualifies"]), key=priority)
    result["qualified"] = [run["name"] for run in ranked]
    result["best"] = ranked[0]["name"] if ranked else None
    result["selected"] = result["best"] or retained
    return result


def main():
    parser = argparse.ArgumentParser()
    for name in ("repo", "rows", "scores", "inventory", "out"):
        parser.add_argument(f"--{name}", type=Path, required=True)
    args = parser.parse_args()
    inputs = json.loads((args.repo / "needle-training/results/h100-round5-inputs.json").read_text(encoding="utf-8"))
    inventory = json.loads(args.inventory.read_text(encoding="utf-8"))
    result = collect(args.repo, args.rows, args.scores, inventory["jobs"], inputs)
    frozen = json.loads((args.repo / "needle-training/results/h100-heldout-selection.json").read_text(encoding="utf-8"))
    retained = next(run for run in result["results"] if run["name"] == frozen["candidate"])
    shipped = next(run for run in result["results"] if run["name"] == "shipped")
    if (retained["sha256"] != frozen["model_sha256"] or retained["panels"] != frozen["dev_candidate"]
            or shipped["sha256"] != frozen["baseline_model_sha256"] or shipped["panels"] != frozen["dev_baseline"]):
        raise ValueError("paired controls differ from the frozen round 5 selection")
    write_text_atomic(args.out, json.dumps(select(result, frozen["candidate"]), indent=2) + "\n")


if __name__ == "__main__":
    main()
