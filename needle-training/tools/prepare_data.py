import argparse
import glob
import hashlib
import json
import math
import random
import re
import sys
from collections import Counter, defaultdict
from pathlib import Path

SAFETY = {"stop", "human", "sensitive", "cancel", "unlawful", "dnc"}


def norm(text):
    text = text.lower().replace("\u2019", "'")
    text = re.sub(r"[^a-z0-9' ]+", " ", text)
    return re.sub(r"\s+", " ", text).strip()


def token_set(text):
    n = norm(text)
    return frozenset(n.split()) if n else frozenset()


def sha256_file(path):
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def find_jaccard_matches(source_sets, target_sets, threshold, max_examples=20, source_rows=None, target_rows=None):
    freq = Counter()
    for s in source_sets:
        freq.update(s)
    for s in target_sets:
        freq.update(s)
    inv = defaultdict(list)
    sorted_targets = []
    for j, s in enumerate(target_sets):
        if not s:
            sorted_targets.append(())
            continue
        ordered = tuple(sorted(s, key=lambda t: (freq[t], t)))
        sorted_targets.append(ordered)
        plen = len(ordered) - max(1, math.ceil(threshold * len(ordered) - 1e-9)) + 1
        for tok in ordered[:plen]:
            inv[tok].append(j)
    matched_sources = {}
    matched_targets = set()
    examples = []
    for i, s in enumerate(source_sets):
        la = len(s)
        if la == 0:
            continue
        ordered = sorted(s, key=lambda t: (freq[t], t))
        plen = la - max(1, math.ceil(threshold * la - 1e-9)) + 1
        cands = set()
        for tok in ordered[:plen]:
            for j in inv.get(tok, ()):
                cands.add(j)
        best_j = None
        best_jac = 0.0
        for j in cands:
            tset = target_sets[j]
            lb = len(tset)
            if lb == 0:
                continue
            if lb < threshold * la - 1e-9 or la < threshold * lb - 1e-9:
                continue
            inter = len(s & tset)
            jac = inter / (la + lb - inter)
            if jac >= threshold - 1e-12:
                matched_targets.add(j)
                if jac > best_jac:
                    best_jac = jac
                    best_j = j
        if best_j is not None:
            matched_sources[i] = (best_j, best_jac)
            if len(examples) < max_examples and source_rows is not None and target_rows is not None:
                examples.append({
                    "jaccard": round(best_jac, 4),
                    "source_text": source_rows[i]["text"],
                    "source_src": source_rows[i].get("src"),
                    "source_q": source_rows[i].get("q"),
                    "target_text": target_rows[best_j]["text"],
                    "target_src": target_rows[best_j].get("src"),
                    "target_q": target_rows[best_j].get("q"),
                })
    return matched_sources, matched_targets, examples


def find_internal_jaccard_pairs(sets, threshold):
    freq = Counter()
    for s in sets:
        freq.update(s)
    inv = defaultdict(list)
    for i, s in enumerate(sets):
        if not s:
            continue
        ordered = sorted(s, key=lambda t: (freq[t], t))
        plen = len(ordered) - max(1, math.ceil(threshold * len(ordered) - 1e-9)) + 1
        for tok in ordered[:plen]:
            inv[tok].append(i)
    pairs = []
    seen_pairs = set()
    for i, s in enumerate(sets):
        la = len(s)
        if la == 0:
            continue
        ordered = sorted(s, key=lambda t: (freq[t], t))
        plen = la - max(1, math.ceil(threshold * la - 1e-9)) + 1
        for tok in ordered[:plen]:
            for j in inv.get(tok, ()):
                if j <= i:
                    continue
                key = (i, j)
                if key in seen_pairs:
                    continue
                tset = sets[j]
                lb = len(tset)
                if lb < threshold * la - 1e-9 or la < threshold * lb - 1e-9:
                    continue
                inter = len(s & tset)
                jac = inter / (la + lb - inter)
                if jac >= threshold - 1e-12:
                    seen_pairs.add(key)
                    pairs.append((i, j, jac))
    return pairs


def load_jsonl(path):
    with open(path, encoding="utf-8") as f:
        return [json.loads(line) for line in f if line.strip()]


def audit_pair(src_rows, tgt_rows, src_norms, tgt_norms, src_sets, tgt_sets, jac_hi, jac_lo):
    tgt_norm_map = {}
    for j, n in enumerate(tgt_norms):
        if n and n not in tgt_norm_map:
            tgt_norm_map[n] = j
    exact_idx = {}
    exact_examples = []
    for i, n in enumerate(src_norms):
        if n in tgt_norm_map:
            j = tgt_norm_map[n]
            exact_idx[i] = j
            if len(exact_examples) < 20:
                exact_examples.append({
                    "source_text": src_rows[i]["text"],
                    "source_src": src_rows[i].get("src"),
                    "target_text": tgt_rows[j]["text"],
                    "target_src": tgt_rows[j].get("src"),
                })
    hi_src, hi_tgt, hi_ex = find_jaccard_matches(src_sets, tgt_sets, jac_hi, 20, src_rows, tgt_rows)
    lo_src, lo_tgt, lo_ex = find_jaccard_matches(src_sets, tgt_sets, jac_lo, 20, src_rows, tgt_rows)
    return {
        "exact_source_rows": len(exact_idx),
        "exact_examples": exact_examples,
        "jaccard_hi_threshold": jac_hi,
        "jaccard_hi_source_rows": len(hi_src),
        "jaccard_hi_target_rows": len(hi_tgt),
        "jaccard_hi_examples": hi_ex,
        "jaccard_lo_threshold": jac_lo,
        "jaccard_lo_source_rows": len(lo_src),
        "jaccard_lo_target_rows": len(lo_tgt),
        "jaccard_lo_examples": lo_ex,
    }


def make_uf(n):
    parent = list(range(n))

    def find(x):
        while parent[x] != x:
            parent[x] = parent[parent[x]]
            x = parent[x]
        return x

    def union(a, b):
        ra, rb = find(a), find(b)
        if ra != rb:
            if ra < rb:
                parent[rb] = ra
            else:
                parent[ra] = rb

    return find, union


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--repo-root", default="/home/os/train/needle-rebuild")
    ap.add_argument("--out-dir", default="/home/os/train/needle-rebuild-out/data")
    ap.add_argument("--report-dir", default="/home/os/train/needle-rebuild/needle-training/data")
    ap.add_argument("--dev-target", type=int, default=2500)
    ap.add_argument("--jaccard", type=float, default=0.9)
    ap.add_argument("--cluster-jaccard", type=float, default=0.75)
    ap.add_argument("--seed", type=int, default=20261211)
    args = ap.parse_args()

    repo = Path(args.repo_root)
    out_dir = Path(args.out_dir)
    report_dir = Path(args.report_dir)
    out_dir.mkdir(parents=True, exist_ok=True)
    report_dir.mkdir(parents=True, exist_ok=True)

    sys.path.insert(0, str(repo / "needle-training" / "tools"))
    import render as render_mod

    raw_train = load_jsonl(repo / "needle-training" / "data" / "rows-train.jsonl")
    test_pr11 = load_jsonl(repo / "needle-training" / "data" / "rows-test.jsonl")
    test_sim_all = load_jsonl(repo / "needle-training" / "data" / "rows-test-sim.jsonl")
    test_sim_exp = load_jsonl(repo / "needle-training" / "data" / "test-sim-experiment.jsonl")
    holdout_cand = []
    for p in sorted(glob.glob(str(repo / "data" / "candidate" / "holdout-v*.jsonl"))):
        for r in load_jsonl(p):
            r.setdefault("src", "cand:" + Path(p).stem)
            holdout_cand.append(r)

    dev_meta = {}
    for p in sorted(glob.glob(str(repo / "voice" / "Experiment" / "data" / "*.jsonl"))):
        for r in load_jsonl(p):
            if r.get("split") == "dev":
                dev_meta[r["id"]] = {
                    "accept": r.get("accept") or [],
                    "value": r.get("value"),
                    "also": r.get("also") or [],
                    "tag": r.get("tag", ""),
                }

    raw_train_norms = [norm(r["text"]) for r in raw_train]
    raw_train_sets = [token_set(r["text"]) for r in raw_train]
    test_pr11_norms = [norm(r["text"]) for r in test_pr11]
    test_pr11_sets = [token_set(r["text"]) for r in test_pr11]
    test_sim_norms = [norm(r["text"]) for r in test_sim_all]
    test_sim_sets = [token_set(r["text"]) for r in test_sim_all]
    holdout_cand_norms = [norm(r["text"]) for r in holdout_cand]
    holdout_cand_sets = [token_set(r["text"]) for r in holdout_cand]

    before_audit = {
        "raw_train_vs_test_pr11": audit_pair(raw_train, test_pr11, raw_train_norms, test_pr11_norms, raw_train_sets, test_pr11_sets, args.jaccard, 0.8),
        "raw_train_vs_test_sim": audit_pair(raw_train, test_sim_all, raw_train_norms, test_sim_norms, raw_train_sets, test_sim_sets, args.jaccard, 0.8),
        "raw_train_vs_holdout_cand": audit_pair(raw_train, holdout_cand, raw_train_norms, holdout_cand_norms, raw_train_sets, holdout_cand_sets, args.jaccard, 0.8),
    }

    combined_test = test_pr11 + test_sim_all + holdout_cand
    combined_test_norms = set(test_pr11_norms + test_sim_norms + holdout_cand_norms)
    combined_test_sets = test_pr11_sets + test_sim_sets + holdout_cand_sets
    test_jac_matches, _, test_jac_examples = find_jaccard_matches(
        raw_train_sets, combined_test_sets, args.jaccard, 30, raw_train, combined_test
    )

    drops = Counter()
    after_test_filter = []
    removed_test_examples = []
    for i, r in enumerate(raw_train):
        n = raw_train_norms[i]
        if not n:
            drops["empty"] += 1
            continue
        if n in combined_test_norms:
            drops["test_exact"] += 1
            if len(removed_test_examples) < 15:
                removed_test_examples.append({"reason": "test_exact", "text": r["text"], "src": r["src"], "q": r["q"]})
            continue
        if i in test_jac_matches:
            j_idx, jac = test_jac_matches[i]
            drops["test_jaccard_0.9"] += 1
            if len(removed_test_examples) < 25:
                removed_test_examples.append({
                    "reason": "test_jaccard_0.9",
                    "jaccard": round(jac, 4),
                    "train_text": r["text"],
                    "train_src": r["src"],
                    "test_text": combined_test[j_idx]["text"],
                    "test_src": combined_test[j_idx].get("src"),
                })
            continue
        after_test_filter.append(r)

    pr11_first = [r for r in after_test_filter if r["src"].startswith("pr11:")]
    other_rows = [r for r in after_test_filter if not r["src"].startswith("pr11:")]
    ordered_pool = pr11_first + other_rows

    seen_q_text = set()
    dedup_stage1 = []
    for r in ordered_pool:
        key = (r["q"], norm(r["text"]))
        if key in seen_q_text:
            drops["intra_exact_q_text"] += 1
            continue
        seen_q_text.add(key)
        dedup_stage1.append(r)

    by_qo = defaultdict(list)
    for idx, r in enumerate(dedup_stage1):
        by_qo[(r["q"], r["outcome"])].append(idx)

    drop_intra_jac = set()
    removed_intra_examples = []
    for (q, outcome), idxs in by_qo.items():
        if len(idxs) < 2:
            continue
        sub_sets = [token_set(dedup_stage1[idx]["text"]) for idx in idxs]
        pairs = find_internal_jaccard_pairs(sub_sets, args.jaccard)
        for a, b, jac in pairs:
            ia, ib = idxs[a], idxs[b]
            drop_intra_jac.add(ib)
            if len(removed_intra_examples) < 15:
                removed_intra_examples.append({
                    "q": q,
                    "outcome": outcome,
                    "jaccard": round(jac, 4),
                    "kept": dedup_stage1[ia]["text"],
                    "dropped": dedup_stage1[ib]["text"],
                })

    cleaned_pool = []
    for idx, r in enumerate(dedup_stage1):
        if idx in drop_intra_jac:
            drops["intra_jaccard_0.9_q_outcome"] += 1
            continue
        cleaned_pool.append(r)

    pr11_rows = [r for r in cleaned_pool if r["src"].startswith("pr11:")]
    non_pr11_rows = [r for r in cleaned_pool if not r["src"].startswith("pr11:")]

    fam_counts = Counter(r.get("family", "") for r in pr11_rows if r.get("family"))
    n_pr11 = len(pr11_rows)
    find_g, union_g = make_uf(n_pr11)

    fam_owner = {}
    singleton_idxs = []
    for i, r in enumerate(pr11_rows):
        fam = r.get("family", "")
        if fam and fam_counts[fam] > 1:
            if fam in fam_owner:
                union_g(fam_owner[fam], i)
            else:
                fam_owner[fam] = i
        else:
            singleton_idxs.append(i)

    norm_owner = {}
    for i, r in enumerate(pr11_rows):
        n = norm(r["text"])
        if n in norm_owner:
            union_g(norm_owner[n], i)
        else:
            norm_owner[n] = i

    if singleton_idxs:
        sing_sets = [token_set(pr11_rows[i]["text"]) for i in singleton_idxs]
        sing_pairs = find_internal_jaccard_pairs(sing_sets, args.cluster_jaccard)
        for a, b, _ in sing_pairs:
            union_g(singleton_idxs[a], singleton_idxs[b])

    all_pr11_sets = [token_set(r["text"]) for r in pr11_rows]
    cross_pairs = find_internal_jaccard_pairs(all_pr11_sets, args.jaccard)
    for a, b, _ in cross_pairs:
        union_g(a, b)

    groups_by_root = defaultdict(list)
    for i in range(n_pr11):
        groups_by_root[find_g(i)].append(i)

    group_records = []
    for root, idxs in sorted(groups_by_root.items()):
        fams = {pr11_rows[i].get("family", "") for i in idxs if pr11_rows[i].get("family") and fam_counts[pr11_rows[i].get("family", "")] > 1}
        if len(fams) == 1:
            gid = "fam:" + next(iter(fams))
        else:
            gid = "cluster:" + pr11_rows[idxs[0]]["id"]
        for i in idxs:
            pr11_rows[i]["group"] = gid
        outcomes = Counter(pr11_rows[i]["outcome"] for i in idxs)
        safety_cnt = sum(1 for i in idxs if pr11_rows[i]["outcome"] in SAFETY)
        group_records.append({
            "gid": gid,
            "idxs": idxs,
            "size": len(idxs),
            "safety": safety_cnt,
            "primary_outcome": outcomes.most_common(1)[0][0],
        })

    rng = random.Random(args.seed)
    test_outcome_counts = Counter(r["expect"] for r in test_pr11)
    test_total = len(test_pr11)
    target_per_outcome = {}
    for outcome, cnt in test_outcome_counts.items():
        if outcome != "number":
            target_per_outcome[outcome] = args.dev_target * (cnt / test_total)

    by_primary = defaultdict(list)
    for gr in group_records:
        by_primary[gr["primary_outcome"]].append(gr)
    for lst in by_primary.values():
        rng.shuffle(lst)

    selected_gids = set()
    dev_outcome_counts = Counter()
    dev_total = 0

    for outcome, lst in sorted(by_primary.items()):
        quota = target_per_outcome.get(outcome, 0.0)
        for gr in lst:
            if dev_outcome_counts[outcome] >= quota:
                break
            if dev_total + gr["size"] > 2950:
                continue
            selected_gids.add(gr["gid"])
            dev_total += gr["size"]
            for i in gr["idxs"]:
                dev_outcome_counts[pr11_rows[i]["outcome"]] += 1

    if dev_total < 2200:
        remaining = [gr for gr in group_records if gr["gid"] not in selected_gids]
        rng.shuffle(remaining)
        for gr in remaining:
            if dev_total >= args.dev_target:
                break
            if dev_total + gr["size"] > 2950:
                continue
            selected_gids.add(gr["gid"])
            dev_total += gr["size"]
            for i in gr["idxs"]:
                dev_outcome_counts[pr11_rows[i]["outcome"]] += 1

    dev_rows_flat = []
    train_pr11_kept = []
    dev_families = set()
    for r in pr11_rows:
        if r["group"] in selected_gids:
            dev_rows_flat.append(r)
            if r.get("family") and fam_counts[r["family"]] > 1:
                dev_families.add(r["family"])
        else:
            train_pr11_kept.append(r)

    cand_train = []
    sim_train = []
    for r in non_pr11_rows:
        if r["src"].startswith("cand:"):
            r["group"] = "cand:" + (r.get("family") or r["id"])
            cand_train.append(r)
        else:
            r["group"] = "sim:" + r["src"] + ":" + (r.get("family") or r["id"])
            sim_train.append(r)

    candidate_train_rows = train_pr11_kept + cand_train + sim_train

    dev_norms = {norm(r["text"]) for r in dev_rows_flat}
    dev_sets = [token_set(r["text"]) for r in dev_rows_flat]
    cand_train_sets = [token_set(r["text"]) for r in candidate_train_rows]
    dev_jac_matches, _, _ = find_jaccard_matches(cand_train_sets, dev_sets, args.jaccard, 20, candidate_train_rows, dev_rows_flat)

    final_train_rows = []
    removed_dev_examples = []
    for i, r in enumerate(candidate_train_rows):
        if r["group"] in selected_gids or (r.get("family") in dev_families and r["src"].startswith("pr11:")):
            drops["dev_group_or_family"] += 1
            continue
        if norm(r["text"]) in dev_norms:
            drops["dev_exact"] += 1
            if len(removed_dev_examples) < 15:
                removed_dev_examples.append({"reason": "dev_exact", "text": r["text"], "src": r["src"]})
            continue
        if i in dev_jac_matches:
            j_idx, jac = dev_jac_matches[i]
            drops["dev_jaccard_0.9"] += 1
            if len(removed_dev_examples) < 25:
                removed_dev_examples.append({
                    "reason": "dev_jaccard_0.9",
                    "jaccard": round(jac, 4),
                    "train_text": r["text"],
                    "train_src": r["src"],
                    "dev_text": dev_rows_flat[j_idx]["text"],
                })
            continue
        final_train_rows.append(r)

    dev_exp_rows = []
    for r in dev_rows_flat:
        meta = dev_meta[r["id"]]
        dev_exp_rows.append({
            "id": r["id"],
            "q": r["q"],
            "text": r["text"],
            "expect": r["outcome"],
            "outcome": r["outcome"],
            "accept": meta["accept"],
            "also": meta["also"],
            "value": meta["value"],
            "tag": meta["tag"],
            "src": r["src"],
            "family": r.get("family", ""),
            "group": r["group"],
            "split": "dev_holdout",
        })

    train_norms_final = [norm(r["text"]) for r in final_train_rows]
    train_sets_final = [token_set(r["text"]) for r in final_train_rows]
    dev_norms_final = [norm(r["text"]) for r in dev_exp_rows]
    dev_sets_final = [token_set(r["text"]) for r in dev_exp_rows]

    after_audit = {
        "train_vs_test_pr11": audit_pair(final_train_rows, test_pr11, train_norms_final, test_pr11_norms, train_sets_final, test_pr11_sets, args.jaccard, 0.8),
        "dev_vs_test_pr11": audit_pair(dev_exp_rows, test_pr11, dev_norms_final, test_pr11_norms, dev_sets_final, test_pr11_sets, args.jaccard, 0.8),
        "train_vs_dev": audit_pair(final_train_rows, dev_exp_rows, train_norms_final, dev_norms_final, train_sets_final, dev_sets_final, args.jaccard, 0.8),
        "train_vs_test_sim": audit_pair(final_train_rows, test_sim_all, train_norms_final, test_sim_norms, train_sets_final, test_sim_sets, args.jaccard, 0.8),
        "dev_vs_test_sim": audit_pair(dev_exp_rows, test_sim_all, dev_norms_final, test_sim_norms, dev_sets_final, test_sim_sets, args.jaccard, 0.8),
        "train_vs_holdout_cand": audit_pair(final_train_rows, holdout_cand, train_norms_final, holdout_cand_norms, train_sets_final, holdout_cand_sets, args.jaccard, 0.8),
        "dev_vs_holdout_cand": audit_pair(dev_exp_rows, holdout_cand, dev_norms_final, holdout_cand_norms, dev_sets_final, holdout_cand_sets, args.jaccard, 0.8),
    }

    assert 2000 <= len(dev_exp_rows) <= 3000, f"dev count {len(dev_exp_rows)} out of [2000, 3000]"
    for k, v in after_audit.items():
        assert v["exact_source_rows"] == 0, f"{k} exact_source_rows={v['exact_source_rows']}"
        assert v["jaccard_hi_source_rows"] == 0, f"{k} jaccard_hi_source_rows={v['jaccard_hi_source_rows']}"
    train_ids = {r["id"] for r in final_train_rows}
    dev_ids = {r["id"] for r in dev_exp_rows}
    test_ids = {r["id"] for r in test_pr11}
    assert not (train_ids & dev_ids)
    assert not (train_ids & test_ids)
    assert not (dev_ids & test_ids)
    train_pr11_groups = {r["group"] for r in final_train_rows if r["src"].startswith("pr11:")}
    dev_pr11_groups = {r["group"] for r in dev_exp_rows}
    assert not (train_pr11_groups & dev_pr11_groups)

    rows_train_path = out_dir / "rows-train-clean.jsonl"
    rows_dev_path = out_dir / "rows-dev.jsonl"
    rendered_train_path = out_dir / "needle-train-clean.jsonl"

    with open(rows_train_path, "w", encoding="utf-8") as f:
        for r in final_train_rows:
            f.write(json.dumps(r, ensure_ascii=False) + "\n")

    with open(rows_dev_path, "w", encoding="utf-8") as f:
        for r in dev_exp_rows:
            f.write(json.dumps(r, ensure_ascii=False) + "\n")

    rendered_order = list(final_train_rows)
    rng.shuffle(rendered_order)
    with open(rendered_train_path, "w", encoding="utf-8") as f:
        for r in rendered_order:
            f.write(json.dumps(render_mod.render(r), ensure_ascii=False, separators=(",", ":")) + "\n")

    dev_safety = sum(1 for r in dev_exp_rows if r["expect"] in SAFETY)
    train_safety = sum(1 for r in final_train_rows if r["outcome"] in SAFETY)
    pr11_group_sizes = sorted(gr["size"] for gr in group_records)

    summary = {
        "seed": args.seed,
        "jaccard_threshold": args.jaccard,
        "cluster_jaccard_threshold": args.cluster_jaccard,
        "counts": {
            "raw_train": len(raw_train),
            "clean_train": len(final_train_rows),
            "dev": len(dev_exp_rows),
            "test_pr11": len(test_pr11),
            "test_sim_all": len(test_sim_all),
            "test_sim_exp": len(test_sim_exp),
            "holdout_cand": len(holdout_cand),
        },
        "drops": dict(drops),
        "grouping": {
            "pr11_groups_total": len(group_records),
            "pr11_groups_dev": len(selected_gids),
            "pr11_groups_train": len(train_pr11_groups),
            "pr11_group_size_min": pr11_group_sizes[0],
            "pr11_group_size_median": pr11_group_sizes[len(pr11_group_sizes) // 2],
            "pr11_group_size_max": pr11_group_sizes[-1],
            "cand_groups": len({r["group"] for r in final_train_rows if r["src"].startswith("cand:")}),
            "sim_groups": len({r["group"] for r in final_train_rows if r["src"].startswith("sim:")}),
        },
        "split_stats": {
            "train_by_bucket": dict(Counter(r["src"].split(":")[0] for r in final_train_rows)),
            "train_safety": train_safety,
            "train_safety_pct": round(100 * train_safety / len(final_train_rows), 2),
            "dev_safety": dev_safety,
            "dev_safety_pct": round(100 * dev_safety / len(dev_exp_rows), 2),
            "dev_questions": dict(Counter(r["q"] for r in dev_exp_rows)),
            "dev_outcomes": dict(Counter(r["expect"] for r in dev_exp_rows)),
        },
        "before_audit": before_audit,
        "after_audit": after_audit,
        "removed_test_examples": removed_test_examples,
        "removed_intra_examples": removed_intra_examples,
        "removed_dev_examples": removed_dev_examples,
        "hashes": {
            "rows_train_clean_sha256": sha256_file(rows_train_path),
            "rows_dev_sha256": sha256_file(rows_dev_path),
            "needle_train_clean_sha256": sha256_file(rendered_train_path),
        },
    }

    (report_dir / "leakage-report.json").write_text(json.dumps(summary, indent=2) + "\n", encoding="utf-8")

    lines = [
        "# Needle Rebuild Data & Leakage Report",
        "",
        "## Summary Counts",
        "",
        f"- Raw `rows-train.jsonl`: **{len(raw_train):,}** lines",
        f"- Cleaned `rows-train-clean.jsonl`: **{len(final_train_rows):,}** lines (`{summary['split_stats']['train_safety_pct']}%` safety)",
        f"- Held-out `rows-dev.jsonl` (split by group from `pr11`, never from the 4,412 test lines): **{len(dev_exp_rows):,}** lines (`{summary['split_stats']['dev_safety_pct']}%` safety, {len(selected_gids)} groups)",
        f"- Test (`rows-test.jsonl`): **{len(test_pr11):,}** lines (untouched)",
        f"- Sim test (`rows-test-sim.jsonl` / `test-sim-experiment.jsonl`): **{len(test_sim_all):,}** / **{len(test_sim_exp):,}** lines",
        "",
        "## Grouping Method",
        "",
        "- `pr11` rows with a shared `family` (`pr11:seeds` + `pr11:variants`) use `fam:<family>`.",
        f"- Singleton `pr11` rows (`pr11:break1`, `pr11:break2`, un-variated seeds where `family == id`) are clustered via Union-Find on exact normalized text match and token Jaccard >= `{args.cluster_jaccard}` (`cluster:<root_id>`).",
        f"- Any two `pr11` groups containing a pair with exact normalized text match or token Jaccard >= `{args.jaccard}` are merged before splitting, so near-duplicates cannot span `train` and `dev`.",
        f"- Remaining sources carry `cand:<family>` and `sim:<src>:<family>` groups, and any row overlapping `dev` by group, exact text, or Jaccard >= `{args.jaccard}` is dropped from `train`.",
        f"- Total `pr11` groups: **{len(group_records):,}** (size min={pr11_group_sizes[0]}, median={pr11_group_sizes[len(pr11_group_sizes) // 2]}, max={pr11_group_sizes[-1]}).",
        "",
        "## Drops Applied",
        "",
        "| Reason | Rows Dropped |",
        "|---|---|",
    ]
    for reason, cnt in sorted(drops.items()):
        lines.append(f"| `{reason}` | {cnt:,} |")

    lines += [
        "",
        "## Before vs After Leakage Matrix",
        "",
        "| Pair | Before Exact | Before Jaccard >= 0.9 | After Exact | After Jaccard >= 0.9 | After Jaccard >= 0.8 |",
        "|---|---|---|---|---|---|",
    ]
    pair_rows = [
        ("Train vs `rows-test.jsonl` (4,412)", before_audit["raw_train_vs_test_pr11"], after_audit["train_vs_test_pr11"]),
        ("Dev vs `rows-test.jsonl` (4,412)", None, after_audit["dev_vs_test_pr11"]),
        ("Train vs Dev", None, after_audit["train_vs_dev"]),
        ("Train vs `rows-test-sim.jsonl` (14,369)", before_audit["raw_train_vs_test_sim"], after_audit["train_vs_test_sim"]),
        ("Dev vs `rows-test-sim.jsonl` (14,369)", None, after_audit["dev_vs_test_sim"]),
        ("Train vs `candidate/holdout-v*` (644)", before_audit["raw_train_vs_holdout_cand"], after_audit["train_vs_holdout_cand"]),
        ("Dev vs `candidate/holdout-v*` (644)", None, after_audit["dev_vs_holdout_cand"]),
    ]
    for label, bef, aft in pair_rows:
        b_ex = str(bef["exact_source_rows"]) if bef else "-"
        b_hi = str(bef["jaccard_hi_source_rows"]) if bef else "-"
        lines.append(f"| {label} | {b_ex} | {b_hi} | {aft['exact_source_rows']} | {aft['jaccard_hi_source_rows']} | {aft['jaccard_lo_source_rows']} |")

    lines += ["", "## Examples Found & Removed (Raw Train vs Test Sets, Jaccard >= 0.9)", ""]
    for ex in before_audit["raw_train_vs_test_pr11"]["jaccard_hi_examples"][:10]:
        lines.append(f"- `jaccard={ex['jaccard']}` train (`{ex['source_src']}`): `{ex['source_text']}` | test (`{ex['target_src']}`): `{ex['target_text']}`")

    lines += ["", "## Examples Removed (Train vs Sim Test / Candidate Holdout)", ""]
    for ex in before_audit["raw_train_vs_test_sim"]["jaccard_hi_examples"][:5]:
        lines.append(f"- sim `jaccard={ex['jaccard']}` train (`{ex['source_src']}`): `{ex['source_text']}` | sim test: `{ex['target_text']}`")
    for ex in before_audit["raw_train_vs_holdout_cand"]["jaccard_hi_examples"][:5]:
        lines.append(f"- cand `jaccard={ex['jaccard']}` train (`{ex['source_src']}`): `{ex['source_text']}` | cand holdout: `{ex['target_text']}`")

    lines += ["", "## Remaining Near-Matches at Jaccard 0.8..0.9 (Train vs `rows-test.jsonl`)", ""]
    for ex in after_audit["train_vs_test_pr11"]["jaccard_lo_examples"][:10]:
        lines.append(f"- `jaccard={ex['jaccard']}` train (`{ex['source_src']}`): `{ex['source_text']}` | test (`{ex['target_src']}`): `{ex['target_text']}`")

    lines += ["", "## SHA-256 Hashes", ""]
    for k, v in summary["hashes"].items():
        lines.append(f"- `{k}`: `{v}`")

    (report_dir / "leakage-report.md").write_text("\n".join(lines) + "\n", encoding="utf-8")
    print(json.dumps({
        "clean_train": len(final_train_rows),
        "dev": len(dev_exp_rows),
        "dev_safety_pct": summary["split_stats"]["dev_safety_pct"],
        "drops": dict(drops),
        "hashes": summary["hashes"],
    }, indent=2))


if __name__ == "__main__":
    main()
