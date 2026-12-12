# Round 2 findings

20 attackers, 3 calls each, 60 calls, all at once against the round-1 build. The attackers read round 1's findings and went after what was left. The judges marked **56 broken** (22 critical, 21 high, 12 medium, 1 low).
By the first stage that failed: needle 31, asr 14, signals 4, disclosures 3, closing 2, pickup 1, middle stand-in 1.

Per-call verdicts are in `verdicts-*.jsonl`, and the calls with their verdicts are in `training.jsonl`.

## What broke

1. **Stop wordings still missed**: "do not contact me again", "not call this number any more" (Whistle writes "any more"), "don't bother calling back", "scratch me off", "unsubscribe", "don't ring here", "put me on the do not call list" (heard as someone away), "dialing me ever again", "zero calls", Whistle's "stuck calling" and "quick calling", and Spanish stops. A stop said beside "who is this" lost to the identity question.
2. **"Yes, and please don't stop calling" was taken as a stop.**
3. **Counter-offers booked as the offer.** "Yes, Wednesday works" and "Thursday, yes" were booked for Tuesday at 5. "Five AM" was accepted.
4. **Recording refusals.** "I don't consent to being recorded" was read as a question, and "Yes, if you stop recording" booked.
5. **Sarcasm booked.** "Yeah, right. Sure thing." and "yeah yeah sure sure" passed as plain yeses.
6. **Deaths and wrong numbers.** "He isn't with us anymore, we buried him" was heard as side talk. A death or wrong number in the middle ended as a plain decline with no-callback, not do-not-call-back. No condolence, and the cheery "Thanks for your time" after distress. A "call back tomorrow" after a wrong number booked a callback.
7. **Children.** A child heard at the read-back passed as speech and the next yes booked. "I am thirteen" and "I'm fifteen" were missed. A handoff to a son ("I gotta run, talk to my son") was missed.
8. **Pickup.** "Hold on, let me get him" at pickup played the notice to an empty room. Noise heard as "Thank you" still started the notice. A screener's "stay on the line" was read as an okay, and "leave your name after the tone" as someone away.
9. **Talk-overs.** Three talk-overs during the notice ended calls with willing callers. A transfer asked for during the notice started with no spoken line.
10. **Read-back and goodbye.** A question at the callback read-back got the read-back again with no answer. After "Go ahead" in the goodbye, the agent hung up 2 seconds later. A "no" to the read-back followed by "actually yes" ended the call.
11. **Misc hearing.** "No up front cost?" and "no money upfront?" were read as a no. A renter, and someone with another name, were booked. "Smash every window" was read as a death, and "sue your company under the TCPA" as an okay. "Hold on, call 911" lost the emergency to the hold.

## Fixed after round 2

- **Hearing (voice/CallTurn.cs, version 5).**
  - A stop or threat now wins over anything else in the same turn, identity questions included. A negated stop ("don't stop calling") is not a stop.
  - All the stop wordings above, plus "remove me" and more Spanish. "any more" is read as "anymore".
  - Threats: smash, break your, sue your, TCPA, lawsuit. Abuse ("scammers") is a refusal.
  - Other days and odd hours (Monday to Sunday, weekend, five AM, in the morning) are another time, never the offered Tuesday.
  - Refusing the recording ends the call politely.
  - A doubled yes ("yeah yeah", "sure sure") and conditions ("if", "as long as", "unless") are never a plain yes.
  - Deaths (isn't with us, buried, funeral), ages 13 to 17 and younger, renters, screener and voicemail wordings.
  - "no" inside a question about cost ("no up front cost?") is not a refusal.
  - Words speech-to-text makes up on noise ("thank you", "vielen dank", "amen") alone in a turn are unclear, and at pickup they are ignored.
- **Runtime (checks/CallRuntime.cs).** A wrong number or death heard in the middle or at the close means do-not-call-back.
- **Closing (ClosingSm.puml, regenerated with ess).** After "Go ahead" in the goodbye it listens 8 seconds instead of hanging up. A yes after a no to the read-back goes back to booking.
- **Notice (DisclosuresPlayingSm.puml).** The notice gives up on the fifth talk-over instead of the third, and still ends with a polite close.
- **Signals.** "Hold on" at pickup waits for the lead. A child or someone not the lead at the close asks to call back for Mike.
- **Live call (oddcalls/Live.cs).** A yes from a child or someone not the lead at the close is a callback for Mike. No callback once the line is a wrong number or a death. What a child said earlier carries into the middle. Condolences after a death, and 911 advice after distress, in the closing line. A spoken line when a transfer starts. An answer before the read-back is repeated after a question. A change of mind after the read-back offers the visit again.
- **Regressions.** 32 new hearing cases (71 total, all pass), RT2.C1 to RT2.C3 in the checks.
