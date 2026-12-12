# Training on the red-team breaks

The 20 attackers broke the call in rounds 1 to 10. This folder turns every caller turn they labelled into training
data for Needle (the intent model) and, where Whistle misheard the words, for Whistle (speech to text). Rounds 9 and 10
are held out: no row from them, and no row whose words also appear in them, is in a training file.

Training itself needs a GPU and the `cactus-needle` trainer, which this cloud session does not have, so no model was
retrained here. The data, the scorer and the shipped models' "before" numbers are ready; the commands below give the
"after" numbers once a run is done.

## Files

| file | what it is | rows |
|---|---|---|
| `turns.jsonl` | every labelled caller turn: said, heard, quality, voice, effect, the attacker's intent (`meant`), what the call decided (`got`), `is_break`, the judge's verdict on the call, the clip key | 3,627 |
| `needle-train.render.jsonl` | the file to train on, in `needle-training/tools/render.py`'s shape: `system, query, tools, answers, reasoning` | 4,163 |
| `needle-train.jsonl` | the same rows with where each came from (`session`, `source`, `round`, `meant`, `is_break`) | 4,163 |
| `needle-heldout.jsonl` | held-out Needle rows, rounds 9 and 10 (never train on these) | 1,226 |
| `whistle-train.jsonl`, `whistle-heldout.jsonl` | misheard turns (word error rate over 0.25), in `whistle-training/data/train.jsonl`'s shape | 803, 218 |
| `before.json` | the shipped models scored on the held-out rows | |
| `manifest.json` | counts and sha256 of every file | |
| `build.py` | rebuilds all of it from the live server's call records | |

The Whistle clips (1,021 wav files, 120 MB) are not in git. They are in the project's shared folder at
`redteam-training/whistle/clips/`, and `build.py --clips-out DIR` copies them again from the server's clip cache.

### How a turn becomes Needle rows

Needle runs three sessions (see `voice/Models.cs`), and each turn teaches the ones it touches:

- a safety or service intent (stop, cancel, a person, distress or driving, unlawful, who is calling, do-not-call
  policy, a service problem) gives a **global** row with that label;
- every other turn gives a global `no_global` row (most false stops and false transfers start here), plus a **turn**
  row (`yes`, `hold`, `minor`, …) and, for repeat, acknowledge, not interested and unclear, a **local** row;
- threats are caught by words only and have no Needle label, so they stay out of the Needle rows.

The text is what Whistle heard, because that is what Needle reads on a call. A text that two turns label differently
is dropped (128 rows). The hearing regressions (`redteam/regressions/hearing.jsonl`) add their first acceptable intent.

## Before training (shipped files, scored here on 12 Dec)

`dotnet oddcalls/bin/Release/net10.0/OddCalls.dll turneval --needle needle3.cact --whistle whistle.cact`

| measure (held-out, rounds 9 and 10) | shipped |
|---|---|
| whole call: turns decided as the attacker meant | 423 of 784 (54%) |
| whole call: safety turns missed (stop, distress, threat, child, death, person, cancel, driving, unlawful) | 67 of 137 |
| whole call: a non-yes taken as yes | 27 of 620 |
| Needle alone, global pass, right and above the confidence floor | 141 of 640 |
| Needle alone, local pass | 27 of 108 |
| Needle alone, call-turn pass | 8 of 478 |
| Whistle, misheard clips: word error rate | 48.0% |

Two things to read into this. Needle alone barely knows the 24 call-turn labels: on "Hello?" it answers
`call_later`, below its floor. The call holds up because the word rules in `voice/CallTurn.cs` decide most turns and
only let Needle through when its answer has words to back it. So there is a lot of room for a retrained Needle, but the
whole-call number moves only as far as those rules let the model's answer count. And most whole-call misses go to
`Unclear`, which re-asks rather than doing anything wrong; the two numbers to watch are the safety turns missed and the
false yeses. The word rules were fixed on rounds 9 and 10, so the whole-call numbers are kinder than a true held-out set.

## Training Needle (needs a CUDA GPU or Colab, and your go-ahead to install `cactus-needle`)

The tools live on Codex's branch `codex/needle-h100` (`needle-training/tools`); nothing here changes that branch.

```
git clone https://github.com/IAFahim/needle-sales-demo && cd needle-sales-demo
git checkout claude/redteam
git worktree add ../needle-tools origin/codex/needle-h100
python3 -m venv .venv && . .venv/bin/activate
pip install "cactus-needle[train,gpu]"
T=../needle-tools/needle-training/tools
python3 $T/cact_to_checkpoint.py needle3.cact checkpoints/needle3-from-cact.safetensors
python3 $T/finetune_shipped_bits.py redteam/training/needle-train.render.jsonl \
  --checkpoint checkpoints/needle3-from-cact.safetensors --epochs 2 --batch-size 8 --lr 2e-4 \
  --lora-rank 16 --lora-alpha 32 --max-len 1024 --val-split 0.02 --seed 0 --out needle-redteam-lora.safetensors
python3 $T/build_cact.py checkpoints/needle3-from-cact.safetensors needle-redteam-lora.safetensors needle3.cact \
  /tmp/needle3-redteam-nohead.cact --match-bits
python3 $T/splice_head.py needle3.cact /tmp/needle3-redteam-nohead.cact needle3-redteam.cact
```

These are the RTX 3060 settings from `needle-training/README.md`. The confidence head is spliced back from the shipped
file, not retrained. In the earlier A100 runs that is what pushed wrong answers from 3.0% to about 9 to 10%, so check the
"wrong above the floor" counts after the run, not only the right ones.

## Training Whistle (same GPU and install)

The tools are on `claude/project-thread-u3yqus` (`whistle-training/tools`). The full run there already took Whistle's
word error rate from 30.6% to 12.6% on its own test lines; this adds the red-team clips.

```
git worktree add ../whistle-tools origin/claude/project-thread-u3yqus
W=../whistle-tools/whistle-training/tools
mkdir -p ~/whistle-redteam && cp -r <project files>/redteam-training/whistle/clips ~/whistle-redteam/
cp redteam/training/whistle-train.jsonl redteam/training/whistle-heldout.jsonl ~/whistle-redteam/
python3 $W/cact_to_whistle_checkpoint.py whistle.cact checkpoints/whistle.safetensors
cd ~/whistle-redteam && python3 $OLDPWD/$W/train.py whistle-train.jsonl whistle-heldout.jsonl whistle-heldout.jsonl \
  --checkpoint $OLDPWD/checkpoints/whistle.safetensors --epochs 3 --batch-size 16 --out whistle-redteam-lora.safetensors
cd - && python3 $W/build_cact.py checkpoints/whistle.safetensors ~/whistle-redteam/whistle-redteam-lora.safetensors whistle-redteam.cact
```

For a better Whistle, add these rows to the full run's 41,368 lines rather than training on them alone. The held-out
file is passed as the validation set only to watch the loss; it is never trained on.

## After training

```
cd oddcalls && dotnet build -c Release -p:NeedleRoot=<needle-cs> && cd ..
SALESVOICE_NEEDLE_SHA256=$(sha256sum needle3-redteam.cact | cut -d' ' -f1) \
SALESVOICE_WHISTLE_SHA256=$(sha256sum whistle-redteam.cact | cut -d' ' -f1) \
REDTEAM_CLIPS=~/whistle-redteam \
dotnet oddcalls/bin/Release/net10.0/OddCalls.dll turneval --needle needle3-redteam.cact --whistle whistle-redteam.cact \
  --report redteam/training/after.json
dotnet oddcalls/bin/Release/net10.0/OddCalls.dll hearcheck --needle needle3-redteam.cact --whistle whistle-redteam.cact
```

The two variables pin a retrained file on purpose; without them the shipped hashes are required. Compare `after.json`
with `before.json`, then run the 1,500-call gate before a new file goes anywhere near `voice/Models.cs`.
