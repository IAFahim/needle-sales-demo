# State and evidence review

Scope: the delivered offline Needle/Whistle scenario replay, not telephony, speech assurance, booking permissions, MCP, or production certification. Baseline ZIP SHA-256: `dc0c3ffae41591fe8a8380738b0452c28bc851704874b7c4abac49a420c1fa31`. Needle model SHA-256: `c9d915eca282ed42d1a09b143b592adb4cc6744ffe2d294adf5cfc5548170c38`.

## Positive evidence

| Domain | Oracle | Result |
|---|---|---:|
| Playback | A small independent state machine tracks segment number, active receipt, interruption count, talking, completion, close, end and stop. Start before each of the six or seven segments and immediately after completion. Enumerate all 5-symbol suffixes over current, stale and foreign receipt; barge-in; caller-done; hang-up; stop. Compare each intermediate state, not just the last. | 252,105 paths, 2,084,068 transitions matched; all 1,368,882 issued global receipts in the experiment were distinct. |
| Sale decision | Seed each reachable pre-decision or decision stage through trusted fixture transitions at a fixed clock. Cross every typed signal and speech form with ten distinct transcript shapes, partial/final, before/equal/after expiry, and current/stale/foreign/absent prompt. Judge whether a simulated request may be created. | 134,400 rows checked; only the two expected direct-yes spellings with current final unexpired evidence created simulated requests. |
| Weekday dates | For a complete Gregorian 400-year cycle and all seven requested weekdays, independently walk to the next date. For the equal weekday test unresolved choice, then both “today” and “next weekday” follow-ups. | 1,314,873 calendar oracle comparisons passed, including leap years and all day alignments. |

The playback oracle is exhaustive only for the stated alphabet, prefixes, and suffix length; it does not quotient hidden states or claim an arbitrary-depth proof. The sale matrix varies one event against fixed trusted prefixes and one stale-prompt construction, not every past sequence. The date arithmetic follows `delta = (target - today + 7) mod 7`: among offsets 1–6, the matching weekday is unique; offset zero intentionally remains ambiguous until the caller specifies today or next week. A Gregorian cycle adds exactly 146,097 days, divisible by seven. The executable cycle checks therefore cover the repeating weekday pattern for the supported simple grammar; they do not test parsing arbitrary language, date limits outside the tested cycle, or time-zone inference.

From the code structure, a nonzero receipt is invalidated before advancing, and only a matching receipt can increment the index. This supports a local inductive argument for one advance per issued receipt while calls are driven serially, the receipt counter does not wrap, and transport remains trusted. Fresh portable replay receipt numbers start at 1 per scenario case; they are not credentials or collision-resistant across cases. The unscoped public `PlaybackDone` default (implicitly current receipt) and `Fixture*` steps are test-only, not inputs suitable for an external adapter.

There is one simulated-request transition in the post-disclosure state machine; its preconditions are final and current prompt, unexpired fixture, direct speech form and the trimmed ordinal-insensitive exact text “yes”. The offline host only supplies that transition through a typed test fixture, and checks the review hold first. An acknowledgment label does not grant assent. The CLI emits no side effects and should remain separate from any future effect-producing host.

## Counterexamples on the delivered binary

A separately built and exercised CLI with the pinned Needle model found five failing expectations. These are frozen synthetic text regressions, not a sample suitable for estimating live accuracy.

| Case | Observed | Desired |
|---|---|---|
| After quiet pickup generates a callback, in Closing: “Please cancel the callback.” | The classifier correctly returns Cancel. Closing ignores it and callback remains true. | Remove/hold that pending callback without marking permanent do-not-contact. |
| “The caller's example was as follows. Stop calling me.” | The suffix heuristic emits a confirmed Stop. | Reported examples are not current consent or withdrawal. At minimum hold rather than hard-stop. |
| “Is this how you would say it? Stop calling me.” | Confirmed Stop despite the metalinguistic question. | Hold if scope is ambiguous; no hard stop. |
| After quiet pickup and hang-up: “If you need anything else about my request, mail it. Do not call me again.” | Whole-turn conditional guard marks the explicit independent opt-out unclear. Callback is held, but Stop remains false. | The second directive is independent and should record confirmed opt-out. |
| Thursday preference followed by “Do not book Friday.” | The weekday capture is dropped and the entire Thursday proposal is marked withdrawn. | Withdrawal must match a stored target, be a clear global withdrawal, or remain unresolved. |

Separate observability concern: a generic final unresolved turn can latch `ReviewHold` while an existing calendar preference remains in the top-level trace, and a new proposal can be computed on a later turn while still held. This does not book anything. A future client must not mistake the persisted proposal for an actionable state. Expose only a pending diagnostic or mark it explicitly blocked.

## Reuse and integration

Keep generated StateSmith, the typed state/evidence policy and the pure calendar recognizer separate. The scenario CLI should validate and translate, not reproduce state and safety policy. The central typed state machine should own whether consent can progress, whether callbacks can be planned, and whether a date proposal is blocked. In a future host, replace synthetic event strings with session-bound typed receipts (session, prompt version, delivery purpose), never treat a fit or model label as evidence, and attach an explicit calendar proposal version to corrections/withdrawals. A single resolver should combine stop/cancel/ambiguity precedence before any calendars or callback adapters see the result. Preserve reason codes as diagnostics and keep the decision enum closed. Keep one canonical scripted identity reply; model/regex recognition should identify the intent, not carry duplicate reply copy.

## Reproduce

From the demo checkout, using the .NET 10 SDK:

```sh
dotnet run --project qa/council-state/State.csproj -c Release
python3 qa/council-state/witnesses.py --cli /path/to/ScenarioCli.dll --needle /path/to/needle3.cact
```

The executable oracle needs no model files, external packages, or network. The witness script uses the real compiled CLI, a pinned local Needle model, and returns exit 1 if an expectation fails. It intentionally separates known textual failures from passing structural tests. There is no new Whistle or naturally spoken audio claim.
