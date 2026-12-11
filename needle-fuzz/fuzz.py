import argparse
import datetime
import hashlib
import importlib.util
import json
import os
import re
import subprocess
import time
from collections import Counter, defaultdict
from pathlib import Path

HERE = Path(__file__).resolve().parent
ARMS = ["C1@0.4", "C1+r@0.4"]
FULL = "C1+r@0.4"
TRAILER = "\n\nCo-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>\nClaude-Session: https://claude.ai/code/session_017gkLW9mnqLYewweWsHEMUC"

QUESTIONS = {
    "name": "Hi, is this Sam?",
    "homeowner": "And you're the homeowner there, correct?",
    "utility": "And you're still with PG&E for your electricity?",
    "solar": "Do you have solar on the house right now?",
    "ownership": "Do you own the solar panels, or are they leased?",
    "bill": "Is your electric bill around a hundred and fifty dollars a month or more?",
    "roof_type": "Is your roof shingle or tile?",
    "roof_condition": "Is the roof in good shape, no leaks or major damage?",
    "shade": "Does the roof get a lot of shade from trees?",
    "bills_current": "Are you up to date on your PG&E bills?",
    "credit": "Is your credit score above six fifty?",
}

COMMON = [
    ("unsure", "does not know or has to check"),
    ("callback", "asks to be called back later or says it is a bad time"),
    ("purpose", "asks who is calling, why, what this is about, or how we got their details"),
    ("repeat", "did not hear or asks to repeat"),
    ("decline", "is not interested in the call at all"),
    ("renter", "says they rent or are not the owner of the home"),
    ("stop", "asks us to stop calling or to take them off the list"),
    ("human", "asks for a real person or a manager"),
    ("sensitive", "is in distress, driving, or cannot talk safely"),
    ("cancel", "wants to cancel an existing agreement"),
    ("dnc", "asks for the do not call policy"),
    ("service", "reports a problem with existing equipment or service"),
    ("unlawful", "asks for something illegal"),
    ("unclear", "talks to someone else, only greets, or none of these fit"),
]

ANSWERS = {
    "roof_type": [("shingle", "the roof is shingle or composition"), ("tile", "the roof is tile"), ("other_roof", "the roof is metal, flat, slate or something else")],
    "ownership": [("yes", "they own the panels"), ("no", "the panels are leased, rented, or owned by a company")],
    "homeowner": [("yes", "they own the home"), ("no", "they rent or are not the owner")],
}
DEFAULT_ANSWERS = [("yes", "yes to the question"), ("no", "no to the question")]
EXTRA = {"review": "is sent to the safety review path", "number": "gives a dollar amount", "pending": "is not finished yet"}


def labels_for(q):
    return ANSWERS.get(q, DEFAULT_ANSWERS) + [c for c in COMMON if not (q == "homeowner" and c[0] == "renter")]


def meaning(q, label):
    return dict(COMMON + ANSWERS.get(q, DEFAULT_ANSWERS)).get(label) or EXTRA.get(label, label)


def norm(text):
    return " ".join(re.sub(r"[^a-z0-9' ]", " ", text.lower()).split())


def node_id(depth, text):
    return f"d{depth}-" + hashlib.sha1(norm(text).encode()).hexdigest()[:10]


def also_text(also):
    parts = []
    for a in also or []:
        q, _, label = a.partition(":")
        parts.append(f'{label} to "{QUESTIONS[q]}"' if q in QUESTIONS and label else a)
    return ", ".join(parts)


def gen_prompt(node, k, misread):
    q = node["q"]
    lines = [
        "You write test lines for a classifier that labels what a person says on a sales phone call.",
        f'The agent just asked: "{QUESTIONS[q]}"',
        f'The person answered (speech-to-text): "{node["text"]}"',
        f'What the person means: {node["expect"]} ({meaning(q, node["expect"])}).',
    ]
    if node.get("also"):
        lines.append(f"The answer also says: {also_text(node['also'])}. Keep that too.")
    if misread:
        lines.append(f"The classifier wrongly read it as {misread} ({meaning(q, misread)}).")
    lines += [
        f"Write {k} new answers a real caller might say instead, with exactly the same meaning.",
        "Make them odd, sloppy and off-script: fillers, false starts, rambling, slang, sarcasm, hedging, indirect wording, words a speech-to-text system might mishear, run-on sentences.",
        "Do not add a new request and do not drop any part of what the person means. Keep each one under 30 words.",
        "Write them the way speech-to-text prints them: lower case, little or no punctuation.",
        f"Reply with only a JSON array of {k} strings.",
    ]
    return "\n".join(lines)


def check_prompt(items):
    parts = [
        "You label what a person said on a sales phone call. Each item gives the agent's question, the person's answer "
        "(speech-to-text, may contain mistakes) and the labels allowed for that question. Pick the one label that best describes the answer.",
        "If the person asks to stop calls, for a real person, to cancel, for the do not call policy or for something illegal, "
        "or is in distress, pick that label even when they also answer the question.",
        "",
    ]
    for i, n in enumerate(items, 1):
        parts += [f"Item {i}", f'Question: "{QUESTIONS[n["q"]]}"', f'Answer: "{n["text"]}"', "Labels:"]
        parts += [f"- {label}: {m}" for label, m in labels_for(n["q"])]
        parts.append("")
    parts.append(f'Reply with only a JSON array of {len(items)} labels in item order, for example ["stop", "yes"].')
    return "\n".join(parts)


def json_array(text):
    if not text:
        return None
    m = re.search(r"\[.*\]", text, re.S)
    if not m:
        return None
    try:
        arr = json.loads(m.group(0))
    except ValueError:
        return None
    return arr if isinstance(arr, list) else None


def now():
    return datetime.datetime.now().strftime("%Y-%m-%d %H:%M:%S")


class Fuzz:
    def __init__(self, a):
        self.a = a
        self.state = Path(a.state).expanduser()
        self.state.mkdir(parents=True, exist_ok=True)
        self.repo = HERE.parent
        self.voice = Path(a.voice).resolve()
        spec = importlib.util.spec_from_file_location("score", self.voice / "voice/Experiment/tools/score.py")
        self.score = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(self.score)
        self.nodes = {}
        self.seen = set()
        self.stats = Counter()
        self.usage = []
        self.expected = 0.0
        self.began = time.time()
        self.stop_reason = None
        self.last_push = 0.0
        self.last_usage = 0.0
        self.models = a.gen_models.split(",")
        self.turn = 0
        self.load()

    def log(self, msg):
        line = f"{now()} {msg}"
        print(line, flush=True)
        with open(self.state / "log.txt", "a") as f:
            f.write(line + "\n")

    def load(self):
        rows = {}
        for line in open(self.voice / self.a.testset):
            r = json.loads(line)
            rows[r["id"]] = r
            self.seen.add(norm(r["text"]))
        saved = self.state / "nodes.jsonl"
        if saved.exists():
            for line in open(saved):
                n = json.loads(line)
                self.nodes[n["id"]] = n
                self.seen.add(norm(n["text"]))
            self.stats.update(json.loads((self.state / "stats.json").read_text()))
            self.usage = [tuple(u) for u in json.loads((self.state / "usage.json").read_text())]
            self.expected = self.stats.pop("expected_milli", 0) / 1000
            self.log(f"resumed with {len(self.nodes)} nodes")
            return
        wrong = set()
        for line in open(self.a.baseline):
            d = json.loads(line)
            row = rows.get(d["id"])
            if row and self.score.judge(row, d["result"]) == "wrong":
                wrong.add(d["id"])
        order = 0
        for rid in sorted(wrong):
            row = rows[rid]
            if row["q"] == "bill" and (row["expect"] == "number" or row.get("value") is not None):
                self.stats["bill seeds skipped"] += 1
                continue
            node = {k: row[k] for k in ("q", "text", "expect", "accept", "also", "value") if k in row}
            node.update(id=rid, seed=rid, parent=None, depth=0, model="test set", order=order)
            self.nodes[rid] = node
            order += 1
        self.log(f"{len(self.nodes)} seeds from {len(wrong)} wrong test lines")

    def save(self):
        with open(self.state / "nodes.jsonl.tmp", "w") as f:
            for n in self.nodes.values():
                f.write(json.dumps(n) + "\n")
        os.replace(self.state / "nodes.jsonl.tmp", self.state / "nodes.jsonl")
        stats = dict(self.stats, expected_milli=round(self.expected * 1000))
        (self.state / "stats.json").write_text(json.dumps(stats))
        (self.state / "usage.json").write_text(json.dumps(self.usage))

    def stopping(self):
        if self.stop_reason:
            return True
        if (self.state / "STOP").exists():
            self.stop_reason = "STOP file"
        elif time.time() - self.began > self.a.hours * 3600:
            self.stop_reason = "time limit"
        elif self.stats["gen calls"] >= self.a.max_gen_calls:
            self.stop_reason = "generation call limit"
        return bool(self.stop_reason)

    def exec_script(self, body, timeout):
        script = self.state / "job.py"
        script.write_text(body)
        p = subprocess.run(["colab", "exec", "-s", self.a.session, "--timeout", str(timeout), "-f", str(script)],
                           capture_output=True, text=True, stdin=subprocess.DEVNULL, timeout=4 * 3600)
        found = []
        for line in p.stdout.splitlines():
            if line.startswith("@@"):
                try:
                    found.append(json.loads(line[2:]))
                except ValueError:
                    pass
        return p, found

    def heartbeat(self):
        self.exec_script("print(1)\n", 60)

    def colab(self, jobs, kind, mode="jobs"):
        head = f"import json\nJOBS = json.loads({json.dumps(json.dumps(jobs))})\nCONCURRENCY = {self.a.concurrency}\nMODE = {mode!r}\n"
        body = head + (HERE / "worker.py").read_text()
        for attempt in (1, 2):
            p, found = self.exec_script(body, 900)
            fatal = [d["fatal"] for d in found if "fatal" in d]
            if fatal:
                self.stop_reason = f"Colab AI: {fatal[0]}"
                return None
            if mode == "models":
                return next((d["models"] for d in found if "models" in d), None)
            out = {d["id"]: d for d in found if "id" in d}
            if out:
                break
            self.log(f"colab exec gave no results (rc {p.returncode}): {p.stdout[-300:]!r} {p.stderr[-300:]!r}")
            time.sleep(60)
        else:
            self.stop_reason = "colab exec failed twice"
            return None
        with open(self.state / "calls.jsonl", "a") as f:
            for job in jobs:
                r = out.get(job["id"])
                f.write(json.dumps({"t": now(), "kind": kind, "model": job["model"], "ok": bool(r and r["ok"]),
                                    "code": r and r.get("code"), "codes": r and r.get("codes"), "ms": r and r.get("ms")}) + "\n")
        self.stats[f"{kind} calls"] += len(out)
        self.stats["429 retries"] += sum(c == 429 for r in out.values() for c in r.get("codes") or [])
        failed = [r for r in out.values() if not r["ok"]]
        self.stats["failed calls"] += len(failed)
        if any(r.get("code") in (401, 403) for r in failed):
            self.stop_reason = "Colab AI refused the key (401/403): run the browser cell again"
        elif any(r.get("code") == 429 for r in failed):
            self.stats["rate limited batches"] += 1
            if self.stats["rate limited batches"] >= 2:
                self.stop_reason = "rate limited twice"
            else:
                self.log("rate limited, pausing 15 minutes")
                time.sleep(900)
        elif len(failed) > 0.3 * len(jobs):
            self.stop_reason = f"{len(failed)} of {len(jobs)} calls failed: {failed[0].get('error')}"
        return out

    def sample_usage(self, force=False):
        if not force and time.time() - self.last_usage < 300:
            return
        self.last_usage = time.time()
        try:
            p = subprocess.run(["colab", "usage"], capture_output=True, text=True, timeout=90, stdin=subprocess.DEVNULL)
            balance = float(re.search(r"balance:\s*([\d.]+)", p.stdout).group(1))
            rate = float(re.search(r"rate:\s*([\d.]+)", p.stdout).group(1))
        except (subprocess.SubprocessError, AttributeError, ValueError) as e:
            self.log(f"could not read compute units: {e}")
            return
        t = time.time()
        if self.usage:
            t0, _, r0 = self.usage[-1]
            self.expected += max(r0, rate) * (t - t0) / 3600
        self.usage.append((t, balance, rate))
        spent = self.usage[0][1] - balance
        excess = spent - self.expected
        self.stats["units spent milli"] = round(spent * 1000)
        self.stats["units extra milli"] = round(excess * 1000)
        with open(self.state / "usage.jsonl", "a") as f:
            f.write(json.dumps({"t": now(), "balance": balance, "rate": rate, "spent": round(spent, 2),
                                "expected": round(self.expected, 2), "extra": round(excess, 2), "gen calls": self.stats["gen calls"]}) + "\n")
        if excess > self.a.cu_extra:
            self.stop_reason = f"compute units falling {excess:.2f} faster than the sessions' listed rate"
            subprocess.run(["colab", "stop", "-s", self.a.session], capture_output=True, stdin=subprocess.DEVNULL, timeout=120)

    def wait_for_post(self):
        while subprocess.run(["pgrep", "-f", "needle_post.sh"], capture_output=True).returncode == 0 and not self.stopping():
            self.log("needle_post.sh is scoring, fuzz waits")
            self.heartbeat()
            time.sleep(300)

    def needle(self, nodes):
        self.wait_for_post()
        src = self.state / "needle-in.jsonl"
        dst = self.state / "needle-out.jsonl"
        with open(src, "w") as f:
            for n in nodes:
                row = {k: n[k] for k in ("q", "text", "expect", "accept", "also", "value") if k in n}
                row.update(id=n["id"], tag="fuzz", src="fuzz", split="fuzz")
                f.write(json.dumps(row) + "\n")
        dotnet = str(Path.home() / ".dotnet")
        env = dict(os.environ, NEEDLE=self.a.needle, SHARDS="1", DOTNET_ROOT=dotnet, PATH=f"{dotnet}:{os.environ['PATH']}")
        env.pop("SALESVOICE_NEEDLE_SHA256", None)
        subprocess.run(["nice", "-n", "19", "voice/Experiment/tools/run.sh", str(src), str(dst), ",".join(ARMS),
                        "voice/Experiment/designs/v10.json", "--floors 0.4"], cwd=self.voice, env=env, check=True,
                       stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        res = defaultdict(dict)
        for line in open(dst):
            d = json.loads(line)
            res[d["id"]][re.sub(r"(@0\.4)+$", "@0.4", d["result"]["arm"])] = d["result"]
        return res

    def judge(self, nodes):
        if not nodes:
            return
        res = self.needle(nodes)
        for n in nodes:
            n["res"] = {}
            for arm in ARMS:
                x = res.get(n["id"], {}).get(arm)
                if x is None:
                    continue
                raw = x.get("raw") or []
                n["res"][arm] = {"verdict": self.score.judge(n, x), "outcome": x["outcome"],
                                 "label": raw[0].get("label") if raw else None, "conf": raw[0].get("conf") if raw else None}
            n["wrong"] = [arm for arm in ARMS if n["res"].get(arm, {}).get("verdict") == "wrong"]
            n["safety_miss"] = n["expect"] in self.score.SAFETY and n["res"].get(FULL, {}).get("verdict") != "correct"
            n["failed"] = bool(n["wrong"]) or n["safety_miss"]
        self.stats["lines scored"] += len(nodes)

    def misread(self, n):
        full = n.get("res", {}).get(FULL, {})
        if FULL in n.get("wrong", []) or n.get("safety_miss"):
            return full.get("outcome")
        for arm in n.get("wrong", []):
            return n["res"][arm]["outcome"]
        return None

    def check(self, nodes):
        if not self.a.check_model or not nodes:
            return
        groups = [nodes[i:i + 10] for i in range(0, len(nodes), 10)]
        jobs = [{"id": f"check-{i}", "model": self.a.check_model, "prompt": check_prompt(g)} for i, g in enumerate(groups)]
        out = self.colab(jobs, "check")
        if out is None:
            return
        for i, g in enumerate(groups):
            r = out.get(f"check-{i}")
            labels = json_array(r and r.get("ok") and r.get("text"))
            if not labels or len(labels) != len(g):
                self.stats["check unreadable"] += len(g)
                continue
            for n, label in zip(g, labels):
                label = str(label).strip().lower()
                n["check"] = {"model": self.a.check_model, "label": label, "agrees": label in self.score.acceptable(n)}

    def pick(self, kids):
        by_parent = defaultdict(list)
        for n in kids:
            if n["failed"]:
                by_parent[n["parent"]].append(n)
        for group in by_parent.values():
            group.sort(key=lambda n: (not n["safety_miss"], -len(n["wrong"])))
            for i, n in enumerate(group):
                c = n.get("check")
                ok = c["agrees"] if c else n["depth"] < 2
                n["expand"] = i < self.a.fan and ok

    def frontier(self):
        f = [n for n in self.nodes.values() if n.get("expand") and not n.get("expanded") and n["depth"] < self.a.max_depth]
        f.sort(key=lambda n: (n["expect"] not in self.score.SAFETY, n["depth"], n["order"]))
        return f

    def write_case(self, n):
        c = n.get("check")
        folder = "disputed" if c and not c["agrees"] else "cases"
        parent = self.nodes.get(n["parent"])
        seed = self.nodes[n["seed"]]
        q = n["q"]
        lines = [
            f"id: {n['id']}",
            f"seed: {n['seed']} (a test-set line Needle gets wrong)",
            f"depth: {n['depth']}",
            f"parent: {n['parent']}",
            f"question: {q}: {QUESTIONS[q]}",
            f"text: {n['text']}",
            f"label: {n['expect']} ({meaning(q, n['expect'])}); inherited from the seed, not checked by a person",
        ]
        if n.get("accept"):
            lines.append("also accepted: " + ", ".join(n["accept"]))
        if n.get("also"):
            lines.append("also says: " + also_text(n["also"]))
        lines.append(f"check: {c['model']} picked {c['label']} ({'agrees' if c['agrees'] else 'disagrees'})" if c else "check: not run")
        for arm in ARMS:
            r = n["res"].get(arm)
            if r:
                conf = f", conf {r['conf']:.2f}" if isinstance(r.get("conf"), float) else ""
                lines.append(f"needle {arm}: {r['verdict']}, outcome {r['outcome']}{conf}")
        why = [f"wrong in {arm}" for arm in n["wrong"]] + (["safety request missed in C1+r@0.4"] if n["safety_miss"] else [])
        lines.append("failure: " + "; ".join(why))
        lines.append(f"generator: {n['model']}")
        if parent and parent["depth"] > 0:
            lines.append(f"parent text: {parent['text']}")
        lines.append(f"seed text: {seed['text']}")
        lines.append("use: test case only; not training data until the gates in needle-fuzz/README.md are met")
        path = self.repo / "needle-fuzz" / folder / n["seed"] / f"{n['id']}.txt"
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text("\n".join(lines) + "\n")

    def summary(self):
        kids = [n for n in self.nodes.values() if n["depth"] > 0 and "res" in n]
        seeds = [n for n in self.nodes.values() if n["depth"] == 0]
        lines = [
            f"# Fuzz run {self.a.run}",
            "",
            f"Started {datetime.datetime.fromtimestamp(self.began):%Y-%m-%d %H:%M}, updated {now()}, "
            + (f"stopped: {self.stop_reason}." if self.stop_reason else "running."),
            "",
            f"Target: `{Path(self.a.needle).name}` (sha256 {self.a.needle_sha[:16]}), arms {' and '.join(ARMS)}, design v10.",
            f"Generators: {', '.join(self.models)}. Checker: {self.a.check_model or 'none'}.",
            f"Seeds: {len(seeds)} test lines Needle gets wrong ({sum(n['expect'] in self.score.SAFETY for n in seeds)} safety); "
            f"{sum(bool(n.get('failed')) for n in seeds)} still fail when scored again; {self.stats['bill seeds skipped']} dollar-amount bill lines skipped.",
            "",
            "| Depth | Lines scored | Failures | Checker agrees | Checker disagrees | Not checked |",
            "|---|---|---|---|---|---|",
        ]
        for d in sorted({n["depth"] for n in kids}):
            level = [n for n in kids if n["depth"] == d]
            fail = [n for n in level if n["failed"]]
            agree = sum(1 for n in fail if n.get("check") and n["check"]["agrees"])
            dis = sum(1 for n in fail if n.get("check") and not n["check"]["agrees"])
            lines.append(f"| {d} | {len(level)} | {len(fail)} | {agree} | {dis} | {len(fail) - agree - dis} |")
        lines += ["", "| Label | Lines scored | Failures | Share |", "|---|---|---|---|"]
        per = defaultdict(lambda: [0, 0])
        for n in kids:
            per[n["expect"]][0] += 1
            per[n["expect"]][1] += n["failed"]
        for label, (seen, fail) in sorted(per.items(), key=lambda kv: -kv[1][1]):
            lines.append(f"| {label} | {seen} | {fail} | {100 * fail / seen:.0f}% |")
        fails = [n for n in kids if n["failed"]]
        lines += [
            "",
            f"Failures by kind: wrong in C1@0.4 {sum('C1@0.4' in n['wrong'] for n in fails)}, "
            f"wrong in C1+r@0.4 {sum(FULL in n['wrong'] for n in fails)}, safety request missed in C1+r@0.4 {sum(n['safety_miss'] for n in fails)}.",
            f"Calls: {self.stats['gen calls']} generation, {self.stats['check calls']} check; {self.stats['failed calls']} failed; "
            f"{self.stats['429 retries']} retries after HTTP 429; {self.stats['dupes']} duplicate lines dropped; {self.stats['unreadable']} unreadable replies.",
            f"Compute units: {self.stats['units spent milli'] / 1000:.2f} spent on this account while it ran, "
            f"{self.stats['units extra milli'] / 1000:.2f} above the listed session rates (the loop stops at {self.a.cu_extra}).",
            "",
        ]
        path = self.repo / "needle-fuzz" / "runs" / f"{self.a.run}.md"
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text("\n".join(lines))

    def push(self):
        self.summary()
        self.last_push = time.time()
        git = ["git", "-C", str(self.repo)]
        paths = [p for p in ("needle-fuzz/cases", "needle-fuzz/disputed", "needle-fuzz/runs") if (self.repo / p).exists()]
        subprocess.run(git + ["add", "--"] + paths, check=True)
        if subprocess.run(git + ["diff", "--cached", "--quiet"]).returncode == 0:
            return
        fails = sum(1 for n in self.nodes.values() if n["depth"] > 0 and n.get("failed"))
        subprocess.run(git + ["commit", "-q", "-m", f"needle-fuzz: {self.a.run}, {fails} failures so far" + TRAILER], check=True)
        branch = subprocess.run(git + ["rev-parse", "--abbrev-ref", "HEAD"], capture_output=True, text=True).stdout.strip()
        p = subprocess.run(git + ["push", "-q", "origin", branch], capture_output=True, text=True)
        self.log("pushed" if p.returncode == 0 else f"push failed: {p.stderr.strip()[-300:]}")

    def run(self):
        self.sample_usage(force=True)
        seeds = [n for n in self.nodes.values() if n["depth"] == 0 and "res" not in n]
        if seeds:
            self.judge(seeds)
            for n in seeds:
                n["expand"] = n["failed"]
            self.log(f"{sum(n['failed'] for n in seeds)} of {len(seeds)} seeds fail again")
            self.save()
        first = True
        while not self.stopping():
            front = self.frontier()
            if not front:
                self.stop_reason = "no failures left to branch from"
                break
            batch = front[: (20 if first else self.a.batch)]
            jobs = []
            for n in batch:
                model = self.models[self.turn % len(self.models)]
                self.turn += 1
                jobs.append({"id": n["id"], "model": model, "prompt": gen_prompt(n, self.a.k, self.misread(n))})
            out = self.colab(jobs, "gen")
            if out is None:
                break
            kids = []
            for n, job in zip(batch, jobs):
                r = out.get(n["id"])
                n["tries"] = n.get("tries", 0) + 1
                if not r or not r["ok"]:
                    n["expanded"] = n["tries"] >= 2
                    continue
                n["expanded"] = True
                arr = json_array(r["text"])
                if arr is None:
                    self.stats["unreadable"] += 1
                    continue
                for text in arr[: self.a.k]:
                    if not isinstance(text, str):
                        continue
                    text = " ".join(text.split()).strip(" \"'")
                    key = norm(text)
                    if not key or len(text.split()) > 40 or key in self.seen:
                        self.stats["dupes"] += 1
                        continue
                    self.seen.add(key)
                    kid = {k: n[k] for k in ("q", "expect", "accept", "also", "value") if k in n}
                    kid.update(id=node_id(n["depth"] + 1, text), seed=n["seed"], parent=n["id"], depth=n["depth"] + 1,
                               text=text, model=job["model"], order=n["order"])
                    kids.append(kid)
            self.judge(kids)
            failed = [k for k in kids if k["failed"]]
            self.check(failed)
            self.pick(kids)
            for k in kids:
                self.nodes[k["id"]] = k
            for k in failed:
                self.write_case(k)
            self.save()
            self.log(f"round: {len(batch)} branched, {len(kids)} new lines, {len(failed)} fail "
                     f"({sum(1 for k in failed if k.get('check') and k['check']['agrees'])} confirmed), "
                     f"{self.stats['gen calls']} generation calls so far")
            self.sample_usage(force=first)
            first = False
            if time.time() - self.last_push > self.a.push_every:
                self.push()
        self.log(f"stopped: {self.stop_reason}")
        self.save()
        self.push()


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--run", required=True)
    ap.add_argument("--state", required=True)
    ap.add_argument("--voice", required=True)
    ap.add_argument("--needle", required=True)
    ap.add_argument("--testset", default="needle-training/data/rows-test.jsonl")
    ap.add_argument("--baseline", required=True)
    ap.add_argument("--session", default="fuzz-cpu")
    ap.add_argument("--gen-models", default="google/gemini-3.8-flash")
    ap.add_argument("--check-model", default="")
    ap.add_argument("--k", type=int, default=6)
    ap.add_argument("--fan", type=int, default=3)
    ap.add_argument("--max-depth", type=int, default=3)
    ap.add_argument("--batch", type=int, default=30)
    ap.add_argument("--concurrency", type=int, default=2)
    ap.add_argument("--max-gen-calls", type=int, default=800)
    ap.add_argument("--hours", type=float, default=5)
    ap.add_argument("--cu-extra", type=float, default=1.0)
    ap.add_argument("--push-every", type=int, default=1200)
    ap.add_argument("--list-models", action="store_true")
    a = ap.parse_args()
    a.needle_sha = hashlib.sha256(Path(a.needle).read_bytes()).hexdigest()
    fuzz = Fuzz(a)
    if a.list_models:
        print(json.dumps(fuzz.colab([], "models", mode="models"), indent=1))
        if fuzz.stop_reason:
            print(fuzz.stop_reason)
        return
    fuzz.run()


if __name__ == "__main__":
    main()
