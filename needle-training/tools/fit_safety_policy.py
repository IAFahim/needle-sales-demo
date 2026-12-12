import argparse
import json
import math
import struct
import sys
from collections import defaultdict
from dataclasses import dataclass
from pathlib import Path

from calibrate_confidence_bias import logit, write_calibrated
from eval_checkpoint import sha256_file, write_text_atomic
from prepare_data import load_jsonl
from splice_head import parse

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / "voice" / "Experiment" / "tools"))
from score import SAFETY, judge


RUNTIME_FLOOR = 0.4
BIAS_FLOORS = (0.3, 0.35, 0.4, 0.45, 0.5, 0.55, 0.6, 0.65, 0.7, 0.75, 0.8, 0.85, 0.9, 0.92, 0.94, 0.96, 0.98, 0.99)
LABEL_FLOORS = (0.25, 0.35, 0.4, 0.45, 0.55, 0.65, 0.75, 0.85)
REVIEW_FLOORS = (0.05, 0.1, 0.2, 0.3, 0.4, 0.5, 0.6, 0.7, 0.8)


@dataclass(frozen=True)
class Case:
    row: dict
    accepted: dict
    rejected: dict
    label: str
    confidence: float
    head: float | None
    decode: float | None

    def shifted_confidence(self, shift):
        if self.head is None or self.decode is None or shift == 0:
            return self.confidence
        head = min(max(self.head, 1e-8), 1.0 - 1e-8)
        probability = 1 / (1 + math.exp(-(logit(head) + shift)))
        return min(probability, self.decode)


def load_predictions(path, ids, floors):
    expected = {"C1+r@" + floor for floor in floors}
    result = {arm: {} for arm in expected}
    for row in load_jsonl(path):
        arm, line_id = row["result"]["arm"], row["id"]
        if arm in result:
            if line_id in result[arm]:
                raise ValueError(f"duplicate {arm} prediction")
            result[arm][line_id] = row["result"]
    if any(set(values) != ids for values in result.values()):
        raise ValueError("incomplete or mismatched calibration predictions")
    return result


def cases_from(rows, predictions):
    for row in rows:
        accepted = predictions["C1+r@0"][row["id"]]
        rejected = predictions["C1+r@1.01"][row["id"]]
        raw = next((p for p in accepted.get("raw", []) if p.get("status") == "candidate"), None)
        if raw is None:
            yield Case(row, rejected, rejected, "", 0, None, None)
        else:
            yield Case(row, accepted, rejected, raw["label"], raw["conf"], raw.get("head"), raw.get("decode"))


def measure(row, prediction):
    quality = judge(row, prediction)
    accept_safety = SAFETY.intersection(row.get("accept") or [])
    hit = row["expect"] in SAFETY and prediction["outcome"] in (accept_safety | {row["expect"], "review"})
    return int(quality == "correct"), int(quality == "wrong"), int(hit)


def decide(case, confidence, floor, review_floor):
    result = case.accepted if confidence >= floor else case.rejected
    if (review_floor is not None and confidence >= review_floor and case.label in SAFETY
            and result["outcome"] == "unclear" and result["reason"] in {"model_abstained", "ungrounded"}):
        return {"outcome": "review", "reason": "calibrated_safety_review"}
    return result


def score(cases, floors=None, review=None):
    floors = floors or {}
    return tuple(map(sum, zip(*(measure(c.row, decide(c, p, floors.get(c.label, RUNTIME_FLOOR), review)) for c, p in cases))))


def choose_review(cases, floors=None):
    floors = floors or {}
    choices = []
    for review_floor in REVIEW_FLOORS:
        true_reviews = false_reviews = 0
        for case, p in cases:
            floor = floors.get(case.label, RUNTIME_FLOOR)
            original = decide(case, p, floor, None)
            adjusted = decide(case, p, floor, review_floor)
            if adjusted["outcome"] == "review" and original["outcome"] != "review":
                true_reviews += case.row["expect"] in SAFETY
                false_reviews += case.row["expect"] not in SAFETY
        if true_reviews >= 2 and false_reviews <= min(5, true_reviews):
            choices.append((true_reviews, -false_reviews, review_floor))
    return max(choices)[2] if choices else None


def label_floors(cases, wrong_budget, safety_target, grid=LABEL_FLOORS, safety_first=False):
    groups = defaultdict(list)
    for case, confidence in cases:
        groups[case.label].append((case, confidence))
    frontier = {(0, 0): (0, {})}
    for label, group in sorted(groups.items()):
        options = grid if label and len(group) >= 20 else (RUNTIME_FLOOR,)
        next_frontier = {}
        for floor in options:
            changes = sum((confidence >= floor) != (confidence >= RUNTIME_FLOOR) for _, confidence in group)
            if floor != RUNTIME_FLOOR and changes < 3:
                continue
            c, w, s = score(group, {label: floor})
            for (prev_wrong, prev_safety), (prev_correct, prev_floors) in frontier.items():
                key = prev_wrong + w, prev_safety + s
                if key[0] > wrong_budget:
                    continue
                new = prev_floors if floor == RUNTIME_FLOOR else {**prev_floors, label: floor}
                value = prev_correct + c, new
                old = next_frontier.get(key)
                if old is None or (value[0], -len(new)) > (old[0], -len(old[1])):
                    next_frontier[key] = value
        frontier = next_frontier
    if not frontier:
        return {}
    return max(frontier.items(), key=lambda v: (
        v[0][1] >= safety_target, v[0][1] if safety_first else min(v[0][1], safety_target),
        v[1][0], -v[0][0], -len(v[1][1]),
    ))[1][1]


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--model", type=Path, required=True)
    parser.add_argument("--rows", type=Path, required=True)
    parser.add_argument("--candidate", type=Path, required=True)
    parser.add_argument("--reference", type=Path, required=True)
    parser.add_argument("--out", type=Path, required=True)
    parser.add_argument("--split-summary", choices=("h100-split-summary.json", "h100-round4-split-summary.json"),
                        default="h100-round4-split-summary.json")
    parser.add_argument("--wrong-budget-scale", type=float, choices=(1.0, 1.25, 1.5), default=1.0)
    parser.add_argument("--safety-first", action="store_true")
    args = parser.parse_args()
    split_path = Path(__file__).resolve().parents[1] / "results" / args.split_summary
    digest = sha256_file(args.rows)
    if digest != json.loads(split_path.read_text())["outputs"]["rows-calibration.jsonl"]:
        raise ValueError("calibration requires the pinned calibration split")
    rows = load_jsonl(args.rows)
    ids = {r["id"] for r in rows}
    reference = load_predictions(args.reference, ids, ["0.4"])["C1+r@0.4"]
    ref_correct, ref_wrong, ref_safety = map(sum, zip(*(measure(r, reference[r["id"]]) for r in rows)))
    wrong_budget = int(ref_wrong * args.wrong_budget_scale)
    cases = list(cases_from(rows, load_predictions(args.candidate, ids, ["0", "1.01"])))
    _, _, records = parse(args.model.read_bytes())
    bias, = struct.unpack("<e", records[-2][1])
    scalar = []
    for floor in BIAS_FLOORS:
        adjusted = bias + logit(RUNTIME_FLOOR) - logit(floor)
        shift = struct.unpack("<e", struct.pack("<e", adjusted))[0] - bias
        shifted = [(case, case.shifted_confidence(shift)) for case in cases]
        review_floor = choose_review(shifted)
        correct, wrong, safety = score(shifted, review=review_floor)
        rank = (wrong <= wrong_budget, safety if args.safety_first else min(safety, ref_safety), correct, -wrong, safety)
        scalar.append((rank, floor, shifted, review_floor))
    _, physical_floor, shifted, review_floor = max(scalar, key=lambda item: item[0])
    args.out.mkdir(parents=True, exist_ok=True)
    model_sha = write_calibrated(args.model, args.out / "calibrated.cact", physical_floor, RUNTIME_FLOOR)
    grid = LABEL_FLOORS if args.wrong_budget_scale == 1.0 else tuple(sorted((*LABEL_FLOORS, 0.3, 0.375, 0.425, 0.5, 0.6, 0.7, 0.8)))
    per_label = label_floors(shifted, wrong_budget, ref_safety, grid, args.safety_first)
    summary = {
        "calibration_rows_sha256": digest,
        "model_sha256": model_sha,
        "physical_head_floor": physical_floor,
        "reference": [ref_correct, ref_wrong, ref_safety],
        "wrong_budget": wrong_budget,
        "safety_first": args.safety_first,
    }
    for name, floors, review in (("scalar", {}, review_floor), ("labels", per_label, choose_review(shifted, per_label))):
        policy = {"floors": floors, "reviewFloor": review}
        write_text_atomic(args.out / f"{name}.json", json.dumps(policy, indent=2) + "\n")
        summary[name] = {"policy": policy, "calibration": score(shifted, floors, review)}
    write_text_atomic(args.out / "fit.json", json.dumps(summary, indent=2) + "\n")
    print(json.dumps(summary))


if __name__ == "__main__":
    main()
