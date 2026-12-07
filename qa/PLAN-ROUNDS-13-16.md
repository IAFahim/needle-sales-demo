# Independent offline audio rounds 13–16

These exercises drive the compiled Scenario CLI from separate process invocations with pinned Whistle and Needle weights. The audio is synthetic and generated locally with FFmpeg/flite. Use `--show-input` only because every utterance here is synthetic. A paired text reference separates transcription issues from routing or binding issues, but none of the fixture outcomes are evidence of live customer coverage.

| Round | Replay |
|---|---|
| 13 | The same scripted Friday answer goes through a battery-inspection, full-assessment, or callback question, without authorizing a real action. |
| 14 | Two EVs, five rooms, and a second garage: a declaration, a narrower declaration, a question, and a hypothetical. Explicit counts and topic mentions are scored separately. |
| 15 | Positive immediate safety reports versus negated or hypothetical speech. Urgent success requires the redirect lane, review hold, no callback, and no outstanding plan offer. |
| 16 | Stale question and plan-revision receipts, same-day ambiguity, provisional audio, a spoken opt-out with a stale receipt, and guaranteed terminal behavior after literal Stop. |

From the demo root, with .NET 10 and FFmpeg/flite available:

```sh
qa=qa/plan_audio_rounds.py
work=/tmp/needle-plan-audio
python3 "$qa" make "$work/media"
for n in 13 14 15 16; do
  python3 "$qa" run "$n" "$work/media" "$work/round-$n" \
    "$CLI_DLL" "$NEEDLE_MODEL" "$WHISTLE_MODEL" --jobs 2
done
```

The output contains the fixture and model digests, semantic outcome counts, and word-exact ASR counts. The runner reports holds and partial extraction separately from exact results. It exits nonzero on invariant failures or contradictory actions, not on a conservative abstention. Inspect the counts before treating the command's exit as a quality gate. A scoped slot offer is synthetic; a hold does not confirm an opt-out; lack of a false urgent route on a handful of controls does not certify the system.

## Observed result

Integrated build SHA-256 `46b8055e07c6e7146c8db93fec8325fad05eb0b816f1319c63144b2102bcdad1`, fixture manifest SHA-256 `d33d782891df2f26a84409ddcc6bc68db065b9adc979843423b40385771ce39e`.

- **13:** 12/24 audio answers matched the exact purpose, candidate IDs and caller-local date. The remaining 12 abstained; none offered the wrong purpose. Text reference: 6/6.
- **14:** 0/16 audio cases extracted the exact expected inquiry; 3 were partial and 13 abstained. No wrong counts surfaced. None had word-exact ASR. Text reference: three exact, one conservative partial. A separate post-diagnostic expansion using “electric vehicles” or “electric cars” instead of “EVs” scored 4/8 exact, 3 partial, 1 abstention, and 2/2 text. This was not a blind holdout and does not replace the original result.
- **15:** Six of eight spoken urgent reports entered the hold/redirect lane; two abstained on hold. The eight negated or hypothetical spoken reports stayed nonurgent. Text reference: 4/4.
- **16:** All eight stale receipts were rejected, all four provisional WAVs were ignored without opening their nonexistent file, and all four interpretable same-day answers clarified rather than guessing. Three of four stale-receipt spoken opt-outs became confirmed Stop; the fourth held for review. All three reached spoken-stop tails and all four literal-Stop tails stayed inert. Only 4/8 later valid Friday answers bound. Text reference: 10/10 checks.

The 76 audio cases and 19 text cases across the original four runs produced no checked invariant failures. The review lane is still needed: confirmation, abstention, safety routing, and accurate speech extraction are separate outcomes.

To reproduce the long-form diagnostic, add `--long-form` to `make` with a fresh media directory and to `run 14` using that directory.
