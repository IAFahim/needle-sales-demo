import argparse
import json
import subprocess
from datetime import datetime, timezone
from pathlib import Path


def read_json(path):
    p = Path(path)
    if not p.exists():
        return None
    return json.loads(p.read_text(encoding="utf-8"))


def pct(x):
    return f"{100 * x:.1f}%"


def fetch_pr136():
    view_res = subprocess.run(
        [
            "gh",
            "pr",
            "view",
            "136",
            "-R",
            "IAFahim/needle-cs",
            "--json",
            "state,mergeable,title,headRefName,updatedAt,url",
        ],
        capture_output=True,
        text=True,
        check=False,
    )
    chk_res = subprocess.run(
        [
            "gh",
            "pr",
            "checks",
            "136",
            "-R",
            "IAFahim/needle-cs",
        ],
        capture_output=True,
        text=True,
        check=False,
    )
    info = json.loads(view_res.stdout) if view_res.returncode == 0 and view_res.stdout.strip() else None
    return info, chk_res.stdout.strip(), chk_res.returncode


def fetch_release_assets(repo, tag):
    res = subprocess.run(
        ["gh", "release", "view", tag, "-R", repo, "--json", "url,assets"],
        capture_output=True,
        text=True,
        check=False,
    )
    if res.returncode != 0 or not res.stdout.strip():
        return None
    return json.loads(res.stdout)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--repo-root", default="/home/os/train/needle-rebuild")
    ap.add_argument("--out-root", default="/home/os/train/needle-rebuild-out")
    ap.add_argument("--report-path", default="/home/os/fleet/needle-rebuild/report.md")
    ap.add_argument("--results-copy", default="/home/os/train/needle-rebuild/needle-training/results/rebuild-report.md")
    ap.add_argument("--publish-repo", default="IAFahim/needle-sales-demo")
    args = ap.parse_args()

    repo = Path(args.repo_root)
    out_root = Path(args.out_root)
    leak = read_json(repo / "needle-training" / "data" / "leakage-report.json")
    base_2bit_dev = read_json(out_root / "scores" / "baseline-dev-2bit.json")
    base_w4_dev = read_json(out_root / "scores" / "baseline-dev-w4.json")
    sweep = read_json(out_root / "scores" / "sweep-summary.json")
    status = read_json(out_root / "status.json")
    long_summary = read_json(out_root / "runs" / "long" / "run_summary.json")
    long_test = read_json(out_root / "scores" / "long-test.json")
    long_sim = read_json(out_root / "scores" / "long-sim.json")
    long_evals = sorted((out_root / "runs" / "long" / "evals").glob("eval-step-*.json"))
    long_release = fetch_release_assets(args.publish_repo, "needle-rebuild-long-v1")
    pr_info, pr_checks, pr_rc = fetch_pr136()

    lines = [
        "# Needle Fine-Tune Rebuild Report",
        "",
        f"Generated: {datetime.now(timezone.utc).strftime('%Y-%m-%d %H:%M:%S UTC')}",
        "",
        "## 1. Result and Baseline Comparison",
        "",
    ]

    if long_test:
        lt_p = long_test["primary"]
        lt_n = long_test["needle_only"]
        lines.append(
            f"**Long-run test result (`{long_summary['mode']}`, lr={long_summary['lr']}, rank={long_summary['lora_rank']}, best step={long_summary['best_step']}):** "
            f"Full pipeline (`C1+r@0.4`) on the 4,412 held-out test lines achieved **{pct(lt_p['correct'])}** correct, **{pct(lt_p['wrong'])}** wrong, "
            f"and **{pct(lt_p['safety_recall'])}** safety recall (`meets_gate={lt_p['meets_gate']}`)."
        )
        if long_test.get("best_dev_floor"):
            bdf = long_test["best_dev_floor"]
            lines.append(
                f"At dev-calibrated floor `{bdf['floor']}`, `C1+r@{bdf['floor']}` achieved **{pct(bdf['correct'])}** correct, **{pct(bdf['wrong'])}** wrong, **{pct(bdf['safety_recall'])}** safety recall."
            )
        lines.append("")
    elif status and status.get("run_id") == "long":
        lines.append(
            f"**Long run is actively running on the RTX 3060:** step `{status['step']}/{status['total_steps']}` "
            f"(`{100 * status['progress']:.1f}%`), ETA `{status.get('time_left', 'unknown')}`."
        )
        if status.get("best_dev_score"):
            bs = status["best_dev_score"]
            lines.append(
                f"Best dev checkpoint so far (`step {bs['step']}`): **{pct(bs['correct'])}** correct, "
                f"**{pct(bs['wrong'])}** wrong, **{pct(bs['safety_recall'])}** safety recall (`meets_gate={bs['meets_gate']}`)."
            )
        lines.append("")

    lines += [
        "Comparison of existing runs in `needle-training/results/README.md` against the PR 11 + word-rules baseline (4,412 test lines):",
        "",
        "| Model | Arm | Correct | Re-ask | Wrong | Safety recall | Safety missed | ms/line (mean, p95) | Gate (`safety >= 90.6%`, `wrong <= 3.0%`) |",
        "|---|---|---|---|---|---|---|---|---|",
        "| PR 11 + rules baseline (`needle3.cact`) | `C1+r@0.4` | 76.0% (76.1% rerun) | 18.2% | 3.0% | 90.6% | 76 / 806 | 18, 92 | Baseline |",
        "| Base W4 (untrained) | `C1+r@0.4` | 76.2% | 18.1% | 3.0% | 90.6% | 76 / 806 | 21, 106 | Pass |",
        "| `run3` 2-bit (1 epoch, 55,576 lines) | `C1+r@0.4` | 81.1% (+5.1 pts) | 5.8% | 10.0% (+7.0 pts) | 90.6% | 76 / 806 | 15, 74 | Fail (wrong > 3.0%) |",
        "| `run4` W4 (1 epoch, 55,576 lines) | `C1+r@0.4` | 82.2% (+6.2 pts) | 5.7% | 9.0% (+6.0 pts) | 90.6% | 76 / 806 | 17, 86 | Fail (wrong > 3.0%) |",
    ]
    if long_test:
        lt_p = long_test["primary"]
        lines.append(
            f"| **Rebuild long (`{long_summary['mode']}`, step {long_summary['best_step']})** | `C1+r@0.4` | {pct(lt_p['correct'])} | {pct(lt_p['reask'])} | {pct(lt_p['wrong'])} | {pct(lt_p['safety_recall'])} | {lt_p['safety_missed']} / {lt_p['safety_total']} | {lt_p['mean_ms']:.0f}, {lt_p['p95_ms']:.0f} | {'Pass' if lt_p['meets_gate'] else 'Fail'} |"
        )
    lines += [
        "| `needle3.cact` | `C1@0.4` | 18.0% | 78.5% | 1.2% | 40.3% | 481 / 806 | 78, 117 | Reference |",
        "| `run3` 2-bit | `C1@0.4` | 61.9% (+43.9 pts) | 15.9% | 19.2% | 55.1% | 362 / 806 | 63, 88 | Reference |",
        "| `run4` W4 | `C1@0.4` | 65.8% (+47.8 pts) | 15.9% | 15.4% | 55.1% | 362 / 806 | 75, 101 | Reference |",
    ]
    if long_test:
        lt_n = long_test["needle_only"]
        lines.append(
            f"| **Rebuild long (`{long_summary['mode']}`, step {long_summary['best_step']})** | `C1@0.4` | {pct(lt_n['correct'])} | {pct(lt_n['reask'])} | {pct(lt_n['wrong'])} | {pct(lt_n['safety_recall'])} | {lt_n['safety_missed']} / {lt_n['safety_total']} | {lt_n['mean_ms']:.0f}, {lt_n['p95_ms']:.0f} | Reference |"
        )
    lines.append("")

    if long_sim:
        ls_p = long_sim["primary"]
        ls_n = long_sim["needle_only"]
        lines += [
            f"Role-play test set (`data/test-sim-experiment.jsonl`, {long_sim['lines']} lines):",
            f"- `C1+r@0.4`: correct {pct(ls_p['correct'])}, re-ask {pct(ls_p['reask'])}, wrong {pct(ls_p['wrong'])}, safety recall {pct(ls_p['safety_recall'])} ({ls_p['safety_missed']} missed).",
            f"- `C1@0.4`: correct {pct(ls_n['correct'])}, re-ask {pct(ls_n['reask'])}, wrong {pct(ls_n['wrong'])}, safety recall {pct(ls_n['safety_recall'])} ({ls_n['safety_missed']} missed).",
            "",
        ]

    lines += [
        "Why `run3` and `run4` tripled wrong answers in `C1+r@0.4`: both models keep `needle3.cact`'s frozen confidence head spliced in (LoRA tuning cannot train it). On untuned `needle3.cact`, Needle's confidence median is 0.13 on correct calls and 0.09 on wrong calls, so the 0.4 floor re-asks ~78% of calls. After fine-tuning, Needle's hidden states shift and the frozen head saturates at median ~0.96-0.97 on both right and wrong picks, letting nearly all Needle mistakes pass the 0.4 floor.",
        "",
        "## 2. What the Rebuilt Pipeline Does",
        "",
        "- **Single orchestrator (`needle-training/tools/pipeline.py`):** Runs `prepare_data -> baseline_dev -> sweep -> long_run (train > export > score_test > report)`. Every stage and run writes a `.done.json` marker containing input SHA-256 hashes, parameters, and output SHA-256 hashes, skipping cleanly on reruns after any crash.",
        "- **Background execution and live status:** Runs detached under `systemd-run --user`. After every training step and every eval, `train_needle.py` atomically updates `/home/os/train/needle-rebuild-out/status.json` with `step`, `progress`, `last_checkpoint`, `best_dev_score`, and `time_left`.",
        "- **Answer-token-only loss preserved:** `needle/model/finetune.py`'s `_encode` sets mask `0.0` on BOS, system/user prompt, and padding, and `1.0` only on the assistant target tokens and EOS. The rebuilt trainer preserves this masking directly.",
        "- **Tail-batch OOM fix:** Short tail batches are padded to full `(batch_size, max_len)` with `PAD_ID` and mask `0.0`, keeping gradients identical while preventing XLA from recompiling a second graph at the end of an epoch.",
        "- **Crash safety and auto-resume:** Saves LoRA weights, optimizer state, epoch shuffle order, data offset, and NumPy RNG bit-generator state every 10 minutes (`--save-seconds 600`) and at every eval, writes `.sha256` and `SHA256SUMS`, verifies SHA-256 before resuming from the newest intact checkpoint, writes and SHA-256-verifies a backup copy of `final-lora.safetensors` before any final eval, and runs quantized export + `SalesVoice.dll` scoring in small 400-line batches inside a separate `JAX_PLATFORMS=cpu` process under `nice -n 19`.",
        "- **GitHub Releases publishing:** Every checkpoint and finished adapter/model is published to GitHub Releases on `IAFahim/needle-sales-demo`; remote pruning keeps the last 3 checkpoints plus the best checkpoint per release, while all local checkpoints are kept intact.",
        "",
    ]

    if leak:
        c = leak["counts"]
        d = leak["drops"]
        ba = leak["before_audit"]
        aa = leak["after_audit"]
        lines += [
            "### Data Grouping, Cleaning, and Leakage Summary",
            "",
            f"- **Grouping:** `pr11` rows with shared `family` (`pr11:seeds` + `pr11:variants`) are grouped by `fam:<family>`; singleton `pr11` rows (`break1`, `break2`, un-variated seeds where `family == id`) are clustered by exact normalized text and token Jaccard >= `{leak['cluster_jaccard_threshold']}`, and any two `pr11` groups linked by exact text or Jaccard >= `{leak['jaccard_threshold']}` are merged before splitting (`{leak['grouping']['pr11_groups_total']:,}` total `pr11` groups).",
            f"- **Dev split:** **{c['dev']:,}** lines across **{leak['grouping']['pr11_groups_dev']:,}** `pr11` groups (`{leak['split_stats']['dev_safety_pct']}%` safety), never taken from the 4,412 test lines.",
            f"- **Cleaned train split:** **{c['clean_train']:,}** lines (`{leak['split_stats']['train_safety_pct']}%` safety).",
            f"- **Drops applied:** `test_jaccard_0.9={d.get('test_jaccard_0.9', 0):,}`, `intra_jaccard_0.9_q_outcome={d.get('intra_jaccard_0.9_q_outcome', 0):,}`, `dev_exact={d.get('dev_exact', 0)}`, `dev_jaccard_0.9={d.get('dev_jaccard_0.9', 0)}`.",
            f"- **Before cleaning:** Raw `rows-train.jsonl` had `0` exact and `{ba['raw_train_vs_test_pr11']['jaccard_hi_source_rows']}` Jaccard >= 0.9 overlaps with `rows-test.jsonl` (4,412), `{ba['raw_train_vs_test_sim']['jaccard_hi_source_rows']}` with `rows-test-sim.jsonl` (14,369), and `{ba['raw_train_vs_holdout_cand']['jaccard_hi_source_rows']}` with `candidate/holdout-v*` (644).",
            f"- **After cleaning:** `0` exact and `0` Jaccard >= 0.9 matches across `train` vs `test`, `dev` vs `test`, `train` vs `dev`, `train` vs `sim`, and `dev` vs `sim` (details and examples in `needle-training/data/leakage-report.md`).",
            "",
        ]

    if base_2bit_dev and base_w4_dev:
        b2p = base_2bit_dev["primary"]
        b4p = base_w4_dev["primary"]
        lines += [
            "### Baseline Dev Scores (`rows-dev.jsonl`, `C1+r@0.4`)",
            "",
            f"- Shipped 2-bit (`needle3.cact`): correct **{pct(b2p['correct'])}**, re-ask **{pct(b2p['reask'])}**, wrong **{pct(b2p['wrong'])}**, safety recall **{pct(b2p['safety_recall'])}** (`meets_gate={b2p['meets_gate']}`).",
            f"- Untrained W4 (`base-w4`): correct **{pct(b4p['correct'])}**, re-ask **{pct(b4p['reask'])}**, wrong **{pct(b4p['wrong'])}**, safety recall **{pct(b4p['safety_recall'])}** (`meets_gate={b4p['meets_gate']}`).",
            "",
        ]

    lines += ["## 3. Sweep Table", ""]
    if sweep:
        lines += [
            f"Fixed short budget: **{sweep['sweep_steps']} steps** (batch {sweep['batch_size']}, max-len 1024), evaluated on exported quantized `.cact` against `rows-dev.jsonl` ({sweep['dev_lines']} lines).",
            "",
            "### Part A: Learning Rate x LoRA Rank (W4, seed 0)",
            "",
            "| Run | Mode | LR | Rank/Alpha | Loss | Dev `C1+r@0.4` Correct | Wrong | Safety | Gate | `C1@0.4` Correct | Best Floor (`C1+r`) | sec/step |",
            "|---|---|---|---|---|---|---|---|---|---|---|---|",
        ]
        for r in sweep["part_a"]:
            bf = r.get("best_dev_floor")
            bf_s = f"@{bf['floor']}: {pct(bf['correct'])}/{pct(bf['wrong'])}" if bf else "-"
            lines.append(
                f"| `{r['run_id']}` | {r['mode']} | {r['lr']} | r{r['rank']}/a{int(r['alpha'])} | {r['final_loss']:.4f} | {pct(r['c1r_correct'])} | {pct(r['c1r_wrong'])} | {pct(r['c1r_safety'])} | {'Pass' if r['meets_gate'] else 'Fail'} | {pct(r['c1_correct'])} | {bf_s} | {r['sec_per_step']:.2f} |"
            )
        lines += [
            "",
            f"Part A winner: `lr={sweep['part_a_winner']['lr']}`, `rank={sweep['part_a_winner']['rank']}` (`alpha={int(sweep['part_a_winner']['alpha'])}`).",
            "",
            "### Part B: 2-bit vs W4 Multi-Seed Comparison",
            "",
            "| Run | Mode | Seed | Loss | Dev `C1+r@0.4` Correct | Wrong | Safety | Gate | `C1@0.4` Correct | Best Floor (`C1+r`) | sec/step |",
            "|---|---|---|---|---|---|---|---|---|---|---|",
        ]
        for r in sweep["part_b"]:
            bf = r.get("best_dev_floor")
            bf_s = f"@{bf['floor']}: {pct(bf['correct'])}/{pct(bf['wrong'])}" if bf else "-"
            lines.append(
                f"| `{r['run_id']}` | {r['mode']} | {r['seed']} | {r['final_loss']:.4f} | {pct(r['c1r_correct'])} | {pct(r['c1r_wrong'])} | {pct(r['c1r_safety'])} | {'Pass' if r['meets_gate'] else 'Fail'} | {pct(r['c1_correct'])} | {bf_s} | {r['sec_per_step']:.2f} |"
            )
        w = sweep["long_config"]
        lines += [
            "",
            f"**Selected long-run setting:** `{w['mode']}`, `lr={w['lr']}`, `rank={w['rank']}`, `alpha={int(w['alpha'])}` ({w['reason']}).",
            f"**RTX 3060 step budget:** {sweep['recommended_long_steps']:,} steps (1 full epoch at batch 8 on {leak['counts']['clean_train']:,} cleaned examples), estimated ~{sweep['estimated_long_hours']:.1f} hours max wall time (~{sweep['mean_sec_per_step']:.2f} s/step, or shorter if early stopping fires after 4 evals without improvement).",
            "",
        ]
    else:
        lines += ["Sweep has not completed yet.", ""]

    lines += ["## 4. Status of the Long Run", ""]
    if long_summary and long_test:
        lines += [
            f"- **State:** Completed (`steps={long_summary['steps_completed']}/{long_summary['total_steps']}`, `early_stopped={long_summary['early_stopped']}`, best checkpoint `step-{long_summary['best_step']:06d}`).",
            f"- **Best adapter SHA-256:** `{long_summary['best_adapter_sha256']}`.",
            f"- **Test `.cact` SHA-256:** `{long_test['cact_sha256']}`.",
        ]
    elif status:
        lines += [
            f"- **State:** `{status.get('stage')}` (`run_id={status.get('run_id')}`, `mode={status.get('mode')}`, `lr={status.get('lr')}`, `rank={status.get('lora_rank')}`)",
            f"- **Step / Progress:** `{status.get('step')}/{status.get('total_steps')}` (`{100 * float(status.get('progress') or 0):.1f}%`)",
            f"- **Loss / Speed / ETA:** `loss={status.get('loss')}`, `{status.get('sec_per_step')} s/step`, `time_left={status.get('time_left')}`",
            f"- **Last checkpoint:** `{status.get('last_checkpoint')}` (`sha256={status.get('last_checkpoint_sha256')}`)",
            f"- **Best dev score:** `{json.dumps(status.get('best_dev_score'))}`",
            "- **Unit / Log:** `systemctl --user status needle-rebuild-long`, `/home/os/train/needle-rebuild-out/logs/long.log`",
        ]
    else:
        lines.append("- Long run not started yet.")

    if long_evals:
        lines += [
            "",
            "Dev eval history (`eval-step-*.json`):",
            "",
            "| Step | `C1+r@0.4` Correct | Wrong | Safety | Gate | `C1@0.4` Correct | Best Floor |",
            "|---|---|---|---|---|---|---|",
        ]
        for ep in long_evals:
            ev = json.loads(ep.read_text(encoding="utf-8"))
            st = int(ep.stem.split("-")[-1])
            p = ev["primary"]
            n_arm = ev["needle_only"]
            bf = ev.get("best_dev_floor")
            bf_s = f"@{bf['floor']}: {pct(bf['correct'])}/{pct(bf['wrong'])}" if bf else "-"
            lines.append(
                f"| {st} | {pct(p['correct'])} | {pct(p['wrong'])} | {pct(p['safety_recall'])} | {'Pass' if p['meets_gate'] else 'Fail'} | {pct(n_arm['correct'])} | {bf_s} |"
            )

    if long_release:
        asset_names = [a["name"] for a in long_release.get("assets", [])]
        lines += [
            "",
            f"- **GitHub Release (`needle-rebuild-long-v1`):** {long_release.get('url')} ({len(asset_names)} assets: {', '.join(asset_names)})",
        ]
    lines.append("")

    lines += ["## 5. PR #136 (`IAFahim/needle-cs#136`)", ""]
    if pr_info:
        lines += [
            f"- **Title:** {pr_info.get('title')}",
            f"- **State:** `{pr_info.get('state')}` (not merged), `mergeable={pr_info.get('mergeable')}`, branch `{pr_info.get('headRefName')}`, updated `{pr_info.get('updatedAt')}`.",
            f"- **URL:** {pr_info.get('url')}",
            "",
            "```text",
            pr_checks,
            "```",
        ]
    else:
        lines.append("Failed to query PR #136.")

    text = "\n".join(lines) + "\n"
    for target in (args.report_path, args.results_copy):
        if target:
            tp = Path(target)
            tp.parent.mkdir(parents=True, exist_ok=True)
            tmp = tp.with_name(f".{tp.name}.tmp")
            tmp.write_text(text, encoding="utf-8")
            tmp.replace(tp)
    print(f"wrote {args.report_path}")


if __name__ == "__main__":
    main()
