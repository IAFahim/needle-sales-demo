# Speed-up issues, ready to open

Drafted Dec 10 from timings on one 4-core x64 cloud box (Intel Xeon 2.1 GHz with AVX-512 VNNI, .NET 10.0.115,
needle-cs `c86b0c8`, needle3 `c9d915ec`). Every item has one rule: answers, reasons and Needle scores must stay
bit-identical on the test lines (`qa/homeowner-sim/lines.jsonl`, 27,448 lines) and every gate must give the same
result. A change that makes anything less accurate is dropped, however fast it is. ARM64 speed is untested: no ARM
machine was available.

## needle-cs

### 1. A labelling call spends 80% of its time decoding 40 tokens

**What we saw.** One Needle call in the sales demo (9 labels, `ReasoningBudget = 32`, `MaxCallTokens = 64`) prefills
about 15 tokens and decodes about 40, at 1.5 to 1.7 ms per decoded token. Time to first token is 10 to 17 ms; the
rest is decode. Going from 1 to 4 threads only takes decode from 1.70 to 1.51 ms per token.

**What to do.** Profile decode of a short session (context under 400 tokens) per stage: GEMV, attention, barriers
and thread wake-ups. A step that is barrier-bound at this size may be faster on fewer threads or with spinning
workers. Keep the float order, so the output stays bit-identical.

**How to measure.** `needle bench-e2e needle3.cact <9 label tools> --threads 1,2,4 --profile` and the sales demo's
`qa/bench` (`plain` mode), before and after.

### 2. More threads barely help a short call

**What we saw.** Median Needle turn: about 79 ms on 1 thread, 70 ms on 4 (two interleaved rounds). Answers and scores
were the same at 1, 2 and 4 threads on 4,009 Needle turns.

**What to do.** Find where the per-token cost goes when threads are added (see 1) and whether a short decode should
use fewer workers. Publish a thread-count advice for classifier-size calls.

**How to measure.** Same as 1, plus confirming bit-identical output at each thread count.

### 3. Jump-forward and prompt lookup gave no clear gain on single-label calls

**What we saw.** `JumpForward` and `PromptLookup`, alone or together, kept every answer the same on 1,096 Needle
turns, but their medians (64 to 69 ms) were inside the noise of the plain 4-thread run (67 to 73 ms).

**What to do.** Check how many tokens a single no-argument call actually skips. If the forced run after a label name
is only a few tokens, say so in the docs; if it should be more, fix it.

**How to measure.** Count decoded tokens per call with each option on and off.

### 4. Time the classifier workload on ARM64

**What we saw.** Nothing: no ARM64 machine here. The README's ARM64 figures (79.2 vs 85.1 ms against upstream 4.1.0)
show the smallest lead of all, and phones are the target.

**What to do.** Add the 9-label classifier call to the ARM64 CI timing run, with NEON SDOT and the widening fallback
reported separately, and check bit-identical answers against x64 where the tier allows.

**How to measure.** CI job output: median and p95 per call, tokens decoded per call.

## needle-sales-demo

### 5. The word reader still costs about 1 ms per turn

**What we saw.** After caching parsed patterns (this branch), the word rules take 1.1 ms median and 2.6 ms p95 per turn,
down from 3.3 and 7.5. Nine turns in ten never reach Needle, so this is most of a typical turn.

**What to do.** Profile `Boundary.Classify` per rule. Candidates: `[GeneratedRegex]` for the backtracking patterns
(it does not apply to the `NonBacktracking` ones), fewer string copies per clause, and the repeated `Classify` calls on
the stop paths.

**How to measure.** `qa/bench` `rules` mode, plus bit-identical output on the 27,448 homeowner lines.

### 6. Start-up takes about 3.5 seconds

**What we saw.** `Models` loads in 3.2 to 4.1 s on this box, most of it building the word rules' patterns at warm-up.

**What to do.** Try Native AOT for the voice host and `[GeneratedRegex]` where it applies, and measure load time and
first-turn time.

**How to measure.** `qa/bench` `load_ms` and `first_ms`.
