# Plan review rounds 01–04

Four separately judged offline rounds on one Release build. The final run exercised 26 isolated CLI replays and 134 traced steps. No step authorized a plan, booked a slot, initiated a callback, or emitted an external effect. Real pinned Needle inference ran for final text; these rounds did not use Whistle, telephony, MCP, or live calendars.

Release ScenarioCli SHA-256: `46b8055e07c6e7146c8db93fec8325fad05eb0b816f1319c63144b2102bcdad1`. Additional compiled `plan-checks`: 45 catalog and 266,270 binding assertions passed. The latter includes every operation word of length five over its eight-symbol model. That count is not a count of independently sampled conversations.

## 01. Identical words, different authorized question context: pass

1 replay, 37 steps. Tested all nine ordered pairs of battery inspection, full assessment, and callback prompts. Each of the 18 question openings began with no offer. The same final “Friday” produced exactly the two eligible Friday slots for the current purpose every time, never a slot from another purpose. A catalog slot at local midnight in Asia/Dhaka fell on Thursday in UTC; it still matched the caller-local Friday.

Limit: This suite tests a fixed supported weekday phrase, not other accents, words, or inferred caller dates.

## 02. Replayed, displaced, and reinterpreted scope: failed before fix; passed after

1 replay, 18 final steps. Four stale or wrong-case replies were inert. Reusing an accepted revision ID with changed content, reusing a question ID in the same revision, and trying to restore an earlier revision were all rejected. A truthful identity answer preserved the current question; a real change from Identity to Qualification invalidated it and its offers. A valid same-zone revision could then reuse a question label while rejecting receipts tied to the earlier revision. A different caller time zone was rejected without consuming the new revision label. A subsequent same-zone file with that label was accepted.

The earlier Release failed the genuine path-transition check and independently applied a UTC replacement to an Asia/Dhaka replay. The replay has no trusted local-date update, so it now rejects cross-zone catalog changes rather than reinterpret the date.

Limit: IDs are test-side replay receipts, not cryptographic credentials. Omitting both scope fields deliberately binds to the current question in sequential offline mode. An asynchronous integration should require captured explicit scope, not use the offline default.

## 03. Partial, uncertain, and definitive late opt-outs: pass

2 replays, 17 steps. Hang-up removed all offers; partial stop wording left the call and plan unchanged. A low-quality final opt-out-shaped turn (fixture quality 0.49) after hang-up entered review without asserting a confirmed stop; a definite direct opt-out at the accepted quality threshold (0.50) stopped the call even with an invalid question ID. Later attempts to open a question, replay a date, or use synthetic assent created nothing. Separately, a genuine pending callback from the silent pickup path survived hang-up and was suppressed by a definite late opt-out carrying stale scope.

Limit: These are synthetic text and explicit transport fixtures with declared quality. They do not establish real speech recognition at those quality scores or coverage of all withdrawal phrasings.

## 04. Availability, wall time, and authority boundaries: pass

22 replays, 62 steps. Tried opening a plan question from all 17 named start contexts; only the seven active post-disclosure contexts allowed it. Unavailable Saturday recorded the request with no offer. Raw “yes, book it” never simulated a request. Trusted `FixtureDirectYes` could advance the independent synthetic sale state but cleared the plan, leaving no authorization or reopen path.

From two Friday slots, “at 3 pm” and “at 3 p.m.” each selected exactly the offered 15:00 slot, without narrowing the availability list or authorizing it. A stale or partial time turn did not change selection, an unavailable time cleared selection and asked for clarification, and 15:00 common to two proposed dates never guessed a date. A real DST fold containing 01:30 at both -04:00 and -05:00 likewise did not select either. Stop cleared a selected slot.

Limit: Exact supported time text only. No approximate or inferred time matching, real availability checking, calendar writes, or production approval.

## Reproduce

From the demo checkout:

```sh
dotnet /path/to/ScenarioCli.dll plan-checks
python3 qa/plan_rounds_01_04.py --cli /path/to/ScenarioCli.dll --needle /path/to/needle3.cact
```

The runner builds its own synthetic catalogs in a temporary directory, prints one result per round and returns nonzero if a judge fails. Pass `--round 01`, `02`, `03`, or `04` to run only that round.
