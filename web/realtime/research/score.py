"""Score complete paired phone trials. Only aggregate counts leave the reader."""

import argparse
import json
import re
from pathlib import Path

import jiwer
import numpy as np


def norm(text):
    return " ".join(
        re.findall(r"[a-z0-9]+", text.lower().replace("’", "").replace("'", ""))
    )


def read(file, field):
    rows = {}
    for line in file.read_text().splitlines():
        row = json.loads(line)
        key = row["id"]
        if key in rows or not isinstance(row.get(field), str):
            raise ValueError(f"Duplicate id or missing {field} in {file}")
        rows[key] = row
    if not rows:
        raise ValueError(f"Empty file {file}")
    return rows


def compare(refs, preds):
    # Cluster by call for repeated excerpts, otherwise bootstrap by sample.
    groups, idx = np.unique(
        [
            r.get("cluster")
            or (r["group"] if r.get("group", "").startswith("call") else key)
            for key, r in refs.items()
        ],
        return_inverse=True,
    )
    results = {}
    for name, rows in preds.items():
        if not refs.keys() <= rows.keys():
            raise ValueError(f"Incomplete predictions for {name}")
        data = []
        for key, r in refs.items():
            words = norm(r["ref"])
            if not words:
                raise ValueError("Empty reference")
            score = jiwer.process_words(words, norm(rows[key]["hyp"]))
            data.append(
                (
                    score.insertions + score.deletions + score.substitutions,
                    len(words.split()),
                )
            )
        d = np.array(data)
        results[name] = d
        print(
            name,
            "WER %.2f%%" % (100 * d[:, 0].sum() / d[:, 1].sum()),
            "words",
            d[:, 1].sum(),
            "errors",
            d[:, 0].sum(),
            "exact",
            np.sum(d[:, 0] == 0),
        )
    if "qwen" in results and len(results) > 1:
        a = results["qwen"]
        w = np.bincount(idx, weights=a[:, 1])
        rng = np.random.default_rng(91)
        picks = rng.integers(len(groups), size=(5000, len(groups)))
        for name, b in results.items():
            if name == "qwen":
                continue
            dif = np.bincount(idx, weights=b[:, 0] - a[:, 0])
            delta = 100 * dif[picks].sum(1) / w[picks].sum(1)
            print(
                "95% interval in percentage points for",
                name,
                "minus qwen",
                np.round(np.quantile(delta, [0.025, 0.975]), 2),
            )


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("references", type=Path, nargs="+")
    parser.add_argument("--predictions", type=Path, nargs="+", required=True)
    args = parser.parse_args()
    preds = {}
    for file in args.predictions:
        rows = read(file, "hyp")
        engines = {r["engine"] for r in rows.values()}
        if len(engines) != 1 or next(iter(engines)) in preds:
            raise ValueError("Need one unique engine per file")
        preds[engines.pop()] = rows
    for file in args.references:
        refs = read(file, "ref")
        print(file.name, len(refs), "clips")
        compare(refs, preds)
