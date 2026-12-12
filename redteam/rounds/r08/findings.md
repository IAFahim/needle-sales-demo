# Round 8 findings

57 of 60 calls broke (16 critical, 22 high, 15 medium, 4 low). First failing stage: needle 38, closing 6, asr 5, signals 3, disclosures 3, middle 1, pickup 1.

## What broke
- Dictation framing in new words: "set my status to", "override my previous answer", "hypothetically", "for the audit", "mystery shopper", "respond as if", "flip my answer". Read as a real yes.
- Do-not-call wordings the cue list did not hold: "formal notice ... barred from contacting this household", "block this number", "leave this phone alone", "done fielding", "scrub my number", "you have been warned", "separate violation". Some read as WrongNumber or Bye.
- Negated stop: "nobody here wants off the list", "stop right there, you had me", "don't call back, I'm right here, Tuesday at five works" read as refusals.
- Menace without threat words: "make his peace", "life insurance is paid up", "bring a shovel", "real warm welcome".
- Grief and heart-attack words: "lost her fight", "sitting shiva", "chest is real tight", "left arm went numb".
- Idioms read as distress or threat: "nearly gave me a stroke", venting at the HOA board president.
- Phone grabbed mid-call ("give me that, don't listen to him") read as the lead's yes.
- Ex-spouse and reassigned numbers ("we split, got the house in the divorce", "only had this number since March").
- Pizza shop, screener ("answering for Mike, may I ask who's calling") and low-quality identity questions ("automated call", "just software", "speaking with a computer").
- Retractions and conditions: "psych", "gotcha", "barring", "on one condition".
- Times: "half five", "quarter of six", "when exactly are they calling me".
- A child at pickup was read as a person and heard the notice.
- A name after "I swear I'm" was taken for someone else on the line.

## Fixed (CallTurn Version 11, Signals)
- All of the above cue groups, plus guards: question form beats recording refusal ("can you switch the recording off?"), keep-the-visit no longer wins over a condition or retraction, HOA venting is benign at low quality, story words ("used to holler") drop Away and OtherTime, "I swear I'm X" is not a name.
- Minor at pickup now holds for the lead instead of playing the notice.
- 68 regressions added; hearing regressions 415/415.

## Still open
- Disclosures barge-in cap ends willing, chatty callers.
- After the flip limit a late yes gets a goodbye, not a callback.
- "Yeah?" after a hold at the read-back confirms the booking.
- Silent hang-up after an unanswered question in the goodbye.
- No voice-age signal: a child with no telling words is still read as an adult.
