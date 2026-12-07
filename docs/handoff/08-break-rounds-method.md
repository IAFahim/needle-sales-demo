# The break-round method

Both Pickup and Closing were hardened the same way: five rounds of a breaker trying to make the machine do the wrong thing on a real call, and a judge ruling on each attempt. Every real hole got a fix and a check. The same method should be used for each new stage.

## One round

1. **Brief.** One file per stage, `rounds/<stage>/brief.md`: what the machine is for, which files to read, what is in and out of scope, the StateSmith rules that decide behaviour, and how to run a trace. It also says what matters most. For Closing that was the values the dialer reads afterwards; second, the agent's behaviour on the line.
2. **Breaker.** A fresh AI agent with `breaker.md` plus the brief. It must:
   - give real situations from US phone calls, each with the exact event sequence and the state the machine ends in, run through the real generated code, saying whether it ran it;
   - say in one sentence what a good human sales caller would do instead;
   - not attack classifier accuracy, the pitch or booking itself, or style;
   - not repeat earlier rounds' attacks unless the fix failed;
   - give at most 8 attacks, strongest first.
3. **Judge.** A second fresh agent with `judge.md`, the brief and the attack list. For each attack it reruns the trace, and rules REAL only if the trace agrees, a careful human caller would act differently, and it happens often enough to matter. For each real one it proposes the smallest `.puml` change. New events are allowed only if a real telephony or speech layer can produce them. It ends with "REAL: n of m".
4. **Fix.** The main session applies the fixes (sometimes cheaper hardening for a not-real one), runs `ess r`, adds one check per real attack named after the round and attack number, reruns every check, and scans with `tools/clash.py`.
5. **Write it up.** A table row per attack in the scenario's `rounds.md`: the attack, the ruling, the fix.

For Pickup, a `previous.md` file listed earlier rounds' attacks for the breaker; for Closing the earlier attack files were named in the prompt instead.

The prompts are kept word for word in `rounds/pickup/` and `rounds/closing/` (`brief.md`, `breaker.md`, `judge.md`), with every round's raw `rN-attacks.md` and `rN-verdicts.md`. They refer to scratch folders of the old session (`/tmp/claude-0/...`). To reuse them, make a trace folder of your own: a copy of `checks/` whose `Program.cs` keeps only the helpers, and point the brief at it.

## Results

| Stage | Attacks per round | Real per round | Fixed |
|---|---|---|---|
| Pickup | 8, 8, 8, 8, 5, then 9, 2, 1 | 6, 7, 7, 5, 2, then 1, 0, 0 | 28 |
| Closing | 10, 8, 6, 3, 3, then 3 known gaps, then 10, 3, 3 | 6, 6, 5, 3, 3, then 3, then 3, 1, 0 | 30 |

Rounds 6 to 8 were not run by separate agents: no subagent tool was available, so one session played the breaker and then the judge. The breaker leaned on code: the searches `C.X1` and `C.X2` 10 deep, a Pickup search 8 deep, and a differential search that compares answering an offer at once with saying "bye" first. A useful lesson from them: **compare two routes to the same intent.** Gap 2 and three of round 6's holes were the same words giving a different result after a "bye".

The Dec 7 workstreams used the same method:

| Workstream | Rounds written up in | Separate breaker and judge agents? |
|---|---|---|
| runtime | [11-runtime.md](11-runtime.md) | no, one session |
| seams | [qa/SEAMS.md](../../qa/SEAMS.md) | not stated |
| extractors | [qa/EXTRACTOR-ROUNDS.md](../../qa/EXTRACTOR-ROUNDS.md) | no, one session |
| candidate Mind | [qa/CANDIDATE-MIND.md](../../qa/CANDIDATE-MIND.md) | no, one session |

## Lessons

- **Fixes open new holes.** Most of Closing round 3's attacks came from round 2's fixes, and round 5's from round 4's. Keep going until the real count is low and the attacks are about edge combinations, not common calls.
- **A judge that builds two versions and keeps the smaller one** gave the best fixes (`lastAsked` in Closing round 3).
- **Make the judge rerun every trace.** The traces mostly agreed with the breaker, so rulings turned on whether a careful human caller would act differently and how often it happens. Rerunning kept every ruling about the real code, not the diagram as remembered.
- **One shared parent beats repeated routes.** Pickup round 4's `Identifying` closed several holes at once, because "what answered" then worked from every state.
- **End with a search, not just examples.** In Closing round 5 the breaker searched every event order 11 deep against the dialer rules and found nothing broken; the attacks left were about intent, which only people can judge. The search stays as `C.X1`.
- **Write the dialer rules down as invariants** (the list in [07-checks.md](07-checks.md)). They are what turns a search into a test.
- **Watch StateSmith rule 4** (an internal behaviour and a transition on the same event in one state both fire). It caused a real bug in Pickup, and `clash.py` now catches it.
- **Say what is left.** Each stage's `rounds.md` ends with the known gaps the last round didn't fix.
