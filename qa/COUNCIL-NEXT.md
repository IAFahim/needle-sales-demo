# Next contract and acceptance gates

Keep the CLI shell as transport only. Keep StateSmith and its trusted inputs in charge. The next seam is a small set of typed, grounded properties on a proposal, not model access to a scheduler or generic tool calls.

- **Voice observation:** finality, recognition quality, original text available only under explicit debug opt-in, and turn identity.
- **Typed proposal:** intent, only the closed fields that intent needs, and the exact words grounding each field. Examples: callback request with an optional day/time, stop contact, decline, correction, identity question, or unresolved. No model-provided consent, qualifications, quote, effect receipts, or tool privileges.
- **State and effect decision:** use the current StateSmith state, consent and opt-out gates, versioned offers and read-back. Future external effects must be built only from authorized state, and use idempotent, session-bound receipts. The offline CLI never executes them.

“I'm busy, can you call me later?” must be distinct from permanent opt-out, refusal, and actually booking a callback. Existing Closing already has a `ConfirmingCallback` state. Its historical `callBack` flag becomes true on entry, so a future adapter must not use that flag alone as authorization to schedule. Operational intent, a specific confirmed local slot, and an actual tool receipt are different things. Do not duplicate Closing in the CLI. The present model's intent vocabulary has no callback request with date/time fields; replay and measure this missing seam rather than treating an abstention as correct.

## Three separate grades

1. **Proof or bounded enumeration:** receipt uniqueness/scope, no duplicate advance, no simulated confirmation without a live prompt and delivery evidence, and no callback after review hold. State exactly what the abstraction assumes or bounds.
2. **Speech/language holdouts:** independent conversation families, practical paraphrases, audio/acoustic conditions, changing speakers, interruption, busy/decline/cancel/opt-out contrasts, and likely weird cases. Measure exact recognition, review-hold rate, false hard stops, and unsafe continuation separately. Report complete call outcomes and distribution; do not turn per-turn accuracy into per-call accuracy.
3. **Promotion:** freeze training and calibration before testing. Evaluate model candidates offline before any app update. Retire any cases used in tuning. Preserve original model pins and confidence gates until a candidate is calibrated and wins a fresh, independent comparison. Report residual hard misses and any subgroup regressions.

For perspective, even with zero observed severe failures, a one-sided 95% binomial upper bound below one failure in 10,000 needs about 30,000 independent relevant calls under the sampling assumptions. A small synthetic sweep can find real mistakes; it cannot establish a 99.99% live-call success rate.
