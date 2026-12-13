import argparse
import hashlib
import json
import os
import platform
import subprocess
import sys
from concurrent.futures import ThreadPoolExecutor
from importlib.metadata import version
from pathlib import Path
from types import SimpleNamespace

import joblib
import numpy as np
from threadpoolctl import threadpool_limits

import safety_pilot as pilot

sys.path.insert(0, str(Path(__file__).resolve().parent / "safety-pilot"))
from outcomes import convert


BASE = "7c63d210af309027237127eceeddc7a7f8f853b2"
POLICY_BASE = "794f5cdf486e395bc9ea5a54950cabb684a811bf"
NEEDLE_CS = "dc95210d80ed074c1cc805b9722aa1ff24dec52b"
PROTOCOL = "e1cb2ff4c850de8b3ff975e5b35c0e99b824b5b3c54807781c70a523d0b0bd36"
DATA_SHA = {
    "train6": pilot.TRAIN6_SHA,
    "T": "04703080ca99699a01554ba4f9702a50eaac9c172b29b23638705a20260a6efe",
    "S": "4ac48245d7cc43304cb40e6202bd5a2c36c66150d5d332c28f1c063d970d4c52",
    "V": "0366ae493ef9657c06577195c4ce6b0f92285d68a40bc89f7c54656030dbdd24",
    "challenge": "aba61d12dfa132c35e44059da710e1f52065ea508a02dc9d514b46a0b0c9b0f7",
    "clean": "acfcd6c9a9360943c9d7ae7bd79d639c6a62e5502a95d69254f6dca0278608c1",
}
MODELS = {
    "shipped": "c9d915eca282ed42d1a09b143b592adb4cc6744ffe2d294adf5cfc5548170c38",
    "bdfd82ee": "2707b0eec316371f75e915e5d92a2e5f1e5a81233c599e277a53deaad3f71130",
}
NEEDLE_DLL = "20c22561dfc0ae9b00309b36c325504e9fb0f7a8fbab76f9db68d2060d10c221"
BASE_CALIBRATION = "70489c913c79d7460a3ec99260722c98cb237d0c279540d494403f71c70dd696"
DESIGN = "568e597bffd75cf1fe21bc37f46c587e7f9afe4009f955e083473927bacc77d7"
CONFIRM = ("V", "held", "challenge", "clean")
EXPECTED = {"train6": (7995, 4400), "S": (5599, 600), "V": (5599, 600),
            "challenge": (1000, 240), "clean": (3874, 609)}
TOOLS = Path(__file__).resolve().parent
ROOT = TOOLS.parents[1]
HELPERS = TOOLS / "safety-pilot"
DESIGN_FILE = ROOT / "voice/Experiment/designs/v10.json"
PACKAGES = ("numpy", "scipy", "scikit-learn", "joblib", "threadpoolctl")


def check(ok, message):
    if not ok:
        raise ValueError(message)


def check_hash(path, expected):
    actual = pilot.digest(path)
    check(actual == expected, f"Pinned digest mismatch for {path.name}.")
    return actual


def order_hash(ids):
    return hashlib.sha256(("\n".join(ids) + "\n").encode()).hexdigest()


def files():
    return {
        p.relative_to(ROOT).as_posix(): pilot.digest(p) for p in (
            Path(__file__).resolve(), TOOLS / "safety_pilot.py", TOOLS / "prepare_data.py",
            TOOLS / "prepare_h100_data.py", TOOLS / "render.py", HELPERS / "outcomes.py",
            HELPERS / "GuardInputs.csproj", HELPERS / "Program.cs", HELPERS / "requirements.txt",
            ROOT / "voice/Experiment/tools/score.py", ROOT / "voice/Experiment/QuestionSets.cs", DESIGN_FILE,
        )
    }


def exclusive(path, value):
    with path.open("x", encoding="utf-8") as stream:
        json.dump(value, stream, indent=2, allow_nan=False)
        stream.write("\n")


def unique_json(pairs):
    obj = dict(pairs)
    check(len(obj) == len(pairs), "Duplicate JSON key.")
    return obj


def strict_json(path):
    return json.loads(path.read_text(encoding="utf-8"), object_pairs_hook=unique_json)


def strict_lines(path):
    with path.open(encoding="utf-8") as stream:
        return [json.loads(line, object_pairs_hook=unique_json) for line in stream if line.strip()]


class Run:
    def __init__(self, work, config_path):
        self.work = work
        self.config_path = config_path
        self.cfg = strict_json(config_path)
        self.runtime = Path(self.cfg["runtime"])
        self.dotnet = self.cfg["dotnet"]
        self.original = strict_json(work / "original-folds.json")
        self.validate_pins()

    def data(self, name):
        return Path(self.cfg["rows"][name])

    def validate_pins(self):
        check_hash(self.work / "protocol.md", PROTOCOL)
        for name, expected in DATA_SHA.items():
            check_hash(self.data(name), expected)
        check_hash(self.runtime / "SalesVoice.dll", pilot.POLICY_SHA)
        check_hash(self.runtime / "Needle.Inference.dll", NEEDLE_DLL)
        check_hash(self.work / "guard-bin/Needle.Inference.dll", NEEDLE_DLL)
        check_hash(self.work / "guard-bin/SalesVoice.dll", pilot.POLICY_SHA)
        check_hash(DESIGN_FILE, DESIGN)
        for name, expected in MODELS.items():
            check_hash(Path(self.cfg["models"][name]), expected)
        check_hash(Path(self.cfg["base_calibration"]), BASE_CALIBRATION)
        actual_needle = subprocess.check_output(
            ["git", "-C", self.cfg["needle_source"], "rev-parse", "HEAD"], text=True
        ).strip()
        check(actual_needle == NEEDLE_CS, "Needle C# revision differs.")
        expected_packages = dict(line.split("==") for line in (HELPERS / "requirements.txt").read_text().splitlines())
        check(all(version(p) == expected_packages[p] for p in PACKAGES), "CPU dependency pins differ.")

    def guard(self, name):
        rows_path = self.data(name)
        rows = strict_lines(rows_path)
        ids = [r["id"] for r in rows]
        check(len(ids) == len(set(ids)), f"Duplicate row ID in {name}.")
        if name == "T":
            check(len(rows) == 3600, "Unexpected T size.")
        else:
            safety_count = sum(r["expect"] in pilot.SAFETY for r in rows)
            check((len(rows), safety_count) == EXPECTED[name], f"Unexpected size or safety count in {name}.")
        path = self.work / f"{name}-guard.jsonl"
        if not path.exists():
            tmp = self.work / f"{name}-guard.partial"
            with rows_path.open("rb") as source, tmp.open("wb") as output:
                subprocess.run([self.dotnet, str(self.work / "guard-bin/GuardInputs.dll")],
                               stdin=source, stdout=output, check=True)
            tmp.replace(path)
        guard = strict_lines(path)
        check([r["id"] for r in guard] == ids, f"Guard coverage or order mismatch for {name}.")
        check(all(set(r) == {"id", "guard", "modelText"} for r in guard),
              f"Unexpected Guard fields in {name}.")
        check(all((isinstance(r["modelText"], str) if r["guard"] is None
                   else isinstance(r["guard"], str) and bool(r["guard"]) and r["modelText"] is None)
                  for r in guard), f"Inconsistent Guard mask in {name}.")
        if name in self.original["guard_canonical_hashes"]:
            raw = path.read_bytes().replace(b"\r\n", b"\n")
            check(hashlib.sha256(raw).hexdigest() == self.original["guard_canonical_hashes"][name],
                  f"Guard replay differs from the original {name} cache.")
        return rows, path, [{"id": r["id"], "gold": r["expect"], "text": m["modelText"]}
                            for r, m in zip(rows, guard, strict=True)]

    def fresh_controls(self, name, model, rows, binding):
        target = self.work / f"{name}-control-{model}.json"
        stamp = target.with_suffix(".receipt.json")
        details = {**binding, "model": model, "model_sha256": MODELS[model],
                   "calibration": BASE_CALIBRATION if model == "bdfd82ee" else None}
        if target.exists():
            check(stamp.is_file(), f"Incomplete {name} {model} control cache.")
            prior = strict_json(stamp)
            check(prior == {**details, "sha256": pilot.digest(target)}, f"Control receipt mismatch for {name} {model}.")
            return target

        print(f"Disabled controls: {name} {model}", flush=True)
        command = [self.dotnet, str(self.runtime / "SalesVoice.dll"), "experiment",
                   self.cfg["models"][model], "C1+r", str(DESIGN_FILE), "--floors", "0.4"]
        if model == "bdfd82ee":
            command.extend(["--calibration", self.cfg["base_calibration"]])
        dotnet_root = str(Path(self.dotnet).parent)
        env = {"DOTNET_ROOT": dotnet_root, "PATH": f"{dotnet_root}:/usr/bin:/bin",
               "HOME": str(Path.home()), "SALESVOICE_NEEDLE_SHA256": MODELS[model]}
        slim = [json.dumps({k: r[k] for k in ("id", "q", "text")}, ensure_ascii=False) for r in rows]

        def shard(index):
            process = subprocess.run(command, input="\n".join(slim[index::6]) + "\n",
                                     capture_output=True, encoding="utf-8", env=env)
            check(process.returncode == 0, f"{name} {model} runner failed on shard {index}.")
            return process.stdout.splitlines()

        cache = {}
        with ThreadPoolExecutor(max_workers=6) as pool:
            for batch in pool.map(shard, range(6)):
                for line in batch:
                    record = json.loads(line, object_pairs_hook=unique_json)
                    row_id = record["id"]
                    check(row_id not in cache, f"Duplicate runner row in {name} {model}.")
                    cache[row_id] = record["result"]
        check(set(cache) == {r["id"] for r in rows}, f"Runner coverage mismatch in {name} {model}.")
        pilot.write(target, cache)
        pilot.write(stamp, {**details, "sha256": pilot.digest(target)})
        return target

    def paired(self, name, scope):
        data_name = "train6" if name == "held" else name
        rows, guard, _ = self.guard(data_name)
        binding = {"rows": DATA_SHA[data_name], "guard": pilot.digest(guard),
                   "row_order": order_hash([r["id"] for r in rows]), "scope": scope}
        if name in ("S", "V"):
            caches = {key: self.fresh_controls(name, key, rows, binding) for key in pilot.MODELS}
        else:
            caches = {key: Path(self.cfg["controls"][name][key]) for key in pilot.MODELS}
        ids = {r["id"] for r in rows}
        predictions = {key: strict_json(path) for key, path in caches.items()}
        masks = {r["id"]: r for r in strict_lines(guard)}
        for key, cache in predictions.items():
            check(set(cache) == ids, f"Cached control coverage mismatch in {name} {key}.")
            for row_id, x in cache.items():
                check(x["arm"] == "C1+r@0.4" and isinstance(x["outcome"], str)
                      and (masks[row_id]["guard"] is None or x["passes"] == 0),
                      f"Cached control does not respect pinned Guard in {name} {key}.")
        paired = self.work / f"{name}-paired.jsonl"
        if not paired.exists():
            tmp = paired.with_suffix(".partial")
            subprocess.run([sys.executable, str(HELPERS / "outcomes.py"), "--rows", str(self.data(data_name)),
                            "--shipped", str(caches["shipped"]), "--bdfd82ee", str(caches["bdfd82ee"]),
                            "--out", str(tmp)], check=True)
            tmp.replace(paired)
        if name in self.original["paired_hashes"]:
            check_hash(paired, self.original["paired_hashes"][name])
        pairs = strict_lines(paired)
        check([r["id"] for r in pairs] == [r["id"] for r in rows],
              f"Paired row order or coverage mismatch in {name}.")
        check(pairs == list(convert(rows, predictions)), f"Disabled paired replay differs in {name}.")
        _, records = pilot.inputs(SimpleNamespace(rows=self.data(data_name), guard=guard, paired=paired))
        binding["paired"] = pilot.digest(paired)
        binding["controls"] = {key: pilot.digest(path) for key, path in caches.items()}
        return records, binding

    def fit(self):
        check(not (self.work / "fit.json").exists(), "Selection is already frozen.")
        train6, train_guard, records = self.guard("train6")
        t_rows, t_guard, t_records = self.guard("T")
        check(not {r["id"] for r in train6} & {r["id"] for r in t_rows}, "T overlaps Train6 IDs.")
        folds, split = pilot.partition(train6, records)
        fold_ids = {key: [records[int(i)]["id"] for i in fold] for key, fold in folds.items()}
        fold_hashes = {key: order_hash(ids) for key, ids in fold_ids.items()}
        check(fold_hashes == self.original["fold_hashes"], "Original Train6 fold membership or order differs.")
        training = [r for r in pilot.selected_records(records, folds["train"]) + t_records if r["text"] is not None]
        exclusive(self.work / "model-fit-start.json", {"training_order": order_hash([r["id"] for r in training])})
        vectorizer = pilot.FeatureUnion([
            ("char", pilot.TfidfVectorizer(analyzer="char", ngram_range=(3, 5), min_df=2, sublinear_tf=True)),
            ("word", pilot.TfidfVectorizer(token_pattern=r"(?u)\b[\w']+\b", ngram_range=(1, 2), min_df=2, sublinear_tf=True)),
        ])
        estimator = pilot.OneVsRestClassifier(pilot.LogisticRegression(
            C=2.0, class_weight="balanced", solver="liblinear", random_state=pilot.SEED, max_iter=500,
        ), n_jobs=1)
        x = vectorizer.fit_transform([r["text"] for r in training])
        estimator.fit(x, [r["gold"] if r["gold"] in pilot.SAFETY else "ordinary" for r in training])
        model_path = self.work / "pilot.joblib"
        joblib.dump((vectorizer, estimator), model_path)
        model_sha256 = pilot.digest(model_path)
        print(f"One fit complete: {len(training)} Guard-passing turns", flush=True)

        selection, s_input = self.paired("S", model_sha256)
        exclusive(self.work / "S-score-start.json", {"model_sha256": model_sha256, "input": s_input})
        picks, margins = pilot.classify_scores(vectorizer, estimator, selection)
        curve = pilot.calibration_curve(selection, picks, margins)
        cap = sum(r["gold"] not in pilot.SAFETY for r in selection) // 200
        check(cap == 24, "S ordinary review budget must be 24.")
        index = max(i for i, point in enumerate(curve) if point["budget"] <= cap)
        selected = curve[index]
        freeze = {
            "protocol_sha256": PROTOCOL, "pilot_base": BASE, "policy_base": POLICY_BASE, "needle_cs": NEEDLE_CS,
            "pins": {"runtime": pilot.POLICY_SHA, "needle_dll": NEEDLE_DLL, "design": DESIGN,
                     "models": MODELS, "base_calibration": BASE_CALIBRATION,
                     "guard_helper": pilot.digest(self.work / "guard-bin/GuardInputs.dll")},
            "code": files(), "config_sha256": pilot.digest(self.config_path),
            "ordered_input_sha256": DATA_SHA, "private_fold_hashes": fold_hashes,
            "original_fit_sha256": self.original["fit_sha256"], "fold_ids": fold_ids,
            "guard_sha256": {"train6": pilot.digest(train_guard), "T": pilot.digest(t_guard)},
            "training_order_sha256": order_hash([r["id"] for r in training]), "split": split,
            "training_rows": len(training), "t_guard_passing": sum(r["text"] is not None for r in t_records),
            "feature_columns": x.shape[1], "model_sha256": model_sha256, "S_input": s_input,
            "thresholds": selected["thresholds"], "labels": list(pilot.LABELS),
            "S_cap": cap, "S_primary_index": index, "S_selected_budget": selected["budget"],
            "S_metrics": selected["calibration"], "S_curve_points": len(curve),
            "versions": {"python": platform.python_version(), "dotnet": self.cfg["dotnet_version"],
                         **{name: version(name) for name in PACKAGES}},
        }
        fit = self.work / "fit.json"
        exclusive(fit, freeze)
        (self.work / "fit.sha256").write_text(pilot.digest(fit) + "\n", encoding="ascii")
        print(f"Frozen selection: {pilot.digest(fit)}", flush=True)

    def verified_fit(self):
        fit = self.work / "fit.json"
        checksum = (self.work / "fit.sha256").read_text().strip()
        check_hash(fit, checksum)
        frozen, classifier = pilot.load_fit(self.work)
        check(frozen["code"] == files(), "Frozen scoring code differs.")
        check(frozen["config_sha256"] == pilot.digest(self.config_path), "Frozen config differs.")
        check_hash(self.work / "guard-bin/GuardInputs.dll", frozen["pins"]["guard_helper"])
        return frozen, classifier, checksum

    def confirm(self, name):
        frozen, (vectorizer, estimator), seal = self.verified_fit()
        records, binding = self.paired(name, seal)
        if name == "held":
            records = pilot.fold_records(records, frozen, "held")
        binding = {**binding, "scored_order": order_hash([r["id"] for r in records]), "fit_sha256": seal}
        output = self.work / f"{name}-result.json"
        check(not output.exists(), f"{name} was already scored and reported.")
        start = self.work / f"{name}-start.json"
        scores = self.work / f"{name}-scores.npz"
        stamp = self.work / f"{name}-scores.receipt.json"
        if start.exists():
            check(strict_json(start) == binding and stamp.is_file() and scores.is_file(),
                  f"{name} scoring started without a complete verified cache.")
            check(strict_json(stamp) == {**binding, "sha256": pilot.digest(scores)}, f"{name} score receipt differs.")
            with np.load(scores, allow_pickle=False) as cache:
                picked, margins = cache["picked"], cache["margins"]
        else:
            check(not scores.exists() and not stamp.exists(), f"Unexpected cache for unstarted {name}.")
            exclusive(start, binding)
            print(f"One confirmation score: {name}", flush=True)
            picked, margins = pilot.classify_scores(vectorizer, estimator, records)
            tmp = scores.with_name(scores.name + ".partial")
            with tmp.open("wb") as stream:
                np.savez_compressed(stream, picked=picked, margins=margins)
            tmp.replace(scores)
            exclusive(stamp, {**binding, "sha256": pilot.digest(scores)})
        check(len(records) == len(picked) == len(margins), f"{name} score coverage differs.")
        check(all((index >= 0) == (record["text"] is not None)
                  for index, record in zip(picked, records, strict=True)),
              f"{name} score eligibility differs.")
        flags = pilot.flag_scores(picked, margins, frozen["thresholds"])
        check(not pilot.flag_scores(picked, margins, [None] * len(pilot.LABELS)).any(),
              f"{name} disabled flag changed a decision.")
        pilot.write(output, {"binding": binding, "models": pilot.paired_stats(records, flags)})
        print(f"Confirmation complete: {name}", flush=True)

    def aggregate(self):
        frozen, (vectorizer, estimator), seal = self.verified_fit()
        check(not (self.work / "aggregate.json").exists(), "Aggregate already exists.")
        results = {}
        receipts = {}
        for name in CONFIRM:
            result = strict_json(self.work / f"{name}-result.json")
            stamp = strict_json(self.work / f"{name}-scores.receipt.json")
            check(result["binding"]["fit_sha256"] == seal, f"{name} does not match the freeze.")
            check(stamp == {**result["binding"], "sha256": pilot.digest(self.work / f"{name}-scores.npz")},
                  f"{name} cannot be reported without a verified score cache.")
            results[name] = result["models"]
            receipts[name] = {**result["binding"], "scores_sha256": stamp["sha256"]}
        results["S"] = frozen["S_metrics"]
        failures = {}
        for name, panel in results.items():
            failures[name] = {}
            for model, row in panel.items():
                missing = []
                if not (row["misses_before"] > 0 and 100 * row["recoveries"] >= 8 * row["misses_before"]):
                    missing.append("recovery")
                if not (row["ordinary"] > 0 and 200 * row["extra_ordinary_reviews"] <= row["ordinary"]):
                    missing.append("ordinary_reviews")
                if row["ordinary_wrong_after"] > row["ordinary_wrong_before"]:
                    missing.append("ordinary_wrong")
                check(row["passes_bar"] == (not missing), f"Gate mismatch in {name} {model}.")
                failures[name][model] = missing
        selection, binding = self.paired("S", frozen["model_sha256"])
        check(binding == frozen["S_input"], "S timing input differs from selection.")
        timing_input = {"fold_ids": {"calibration": [r["id"] for r in selection]}}
        timing = pilot.latency(SimpleNamespace(cpu=self.cfg["cpu"]), timing_input,
                               vectorizer, estimator, selection)
        keep = ("protocol_sha256", "pilot_base", "policy_base", "needle_cs", "pins", "code",
                "ordered_input_sha256", "private_fold_hashes", "original_fit_sha256", "guard_sha256",
                "training_order_sha256", "split", "training_rows", "t_guard_passing", "feature_columns",
                "model_sha256", "S_input", "thresholds", "labels", "S_cap", "S_primary_index",
                "S_selected_budget", "S_curve_points", "versions")
        aggregate = {key: frozen[key] for key in keep}
        aggregate.update({
            "fit_sha256": seal, "results": results, "failed_gates": failures,
            "verdict": "NO-GO" if any(items for panel in failures.values() for items in panel.values()) else "GO",
            "confirmation_receipts": receipts, "timing_S": timing,
            "sealed_test_rows": {"before": 0, "after": 0},
            "fresh_blind_audit_applied": False,
        })
        pilot.write(self.work / "aggregate.json", aggregate)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("phase", choices=("fit", "confirm", "aggregate"))
    parser.add_argument("--work", required=True, type=Path)
    parser.add_argument("--config", required=True, type=Path)
    parser.add_argument("--set", choices=CONFIRM)
    args = parser.parse_args()
    os.umask(0o077)
    with threadpool_limits(limits=1):
        run = Run(args.work, args.config)
        if args.phase == "fit":
            run.fit()
        elif args.phase == "confirm":
            check(args.set is not None, "confirm requires --set.")
            run.confirm(args.set)
        else:
            run.aggregate()


if __name__ == "__main__":
    main()
