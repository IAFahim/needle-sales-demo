# Round 5 attacks (breaker-5)

**Setup**
- I tested the repo `ClosingSm.puml` and `ClosingSm.cs`, which include round 4's `OfferDeclined` and `lastAsked != 2` changes.
- The harness is in `work-breaker-5/`. It is a copy of the repo checks, with `Checks.csproj` pointed at the repo `scenarios/*/*.cs`. All 306 checks pass.
- I added an exhaustive search in `work-breaker-5/Brk5.cs`, run with `BRK5=1 DEPTH=n dotnet run`:
  - **Starts:** every combination of the 7 why-flags, an initial `callBack`, and `reschedules` set to 0 or 1 (512 starts).
  - **Search:** a breadth-first search over all 16 events, removing repeated states (state plus every variable).
  - **Realism rules:** `SILENCE_TICK` only while `waitMs > 0`, `SPEECH_DONE` only while `waitMs == 0`, and `TRANSFER_*` only after a hold has started.
  - **Size:** depth 11 visits 2.7 million nodes and reaches the end of the state space.
  - **Invariants checked:**
    - a stop clears every other output,
    - `transferred` comes with no callback and no `cancelTransfer`,
    - `appointmentConfirmed` and `appointmentTentative` are never both on,
    - at an end state, `callbackConfirmed`, `humanCallback` and `appointmentTentative` each come with `callBack`,
    - a started transfer that did not connect is always cancelled,
    - the timer is off while the agent speaks,
    - with nobody talking, every reachable state ends within 15 ticks or `SPEECH_DONE`s.
  - Output: `bfs8.txt`, `bfs10.txt`, `bfs11.txt`.
- The traces for the attacks are the `BRK5T` lines (`BRK5T=1 dotnet run`). Their output is in `traces.txt`.
- I ran every end state below.

**Search result:** no new contradictions in the dialer outputs, and no state where the machine gets stuck.
- The only invariant hits are these:
  - `justHangUp,notInterested,callBack`. This hand-off cannot happen, because Pickup never sets `notInterested`.
  - An open callback offered after "not interested, call me another time" (round 2 #7, by design).
  - The J1 family. An agreed specialist callback, a second request for a person, a "no", then "another time" ends `BACKTOBOOKING cbk=True`. It is rare and already known.

I found three real holes. All three come from the round-4 `OfferDeclined` and `lastAsked != 2` changes.

1. **"No, I can't hold... can someone just call me later?" moves or cancels the confirmed visit**
   - **Situation:** The visit is confirmed for Tuesday. They ask for a person. On hold they say "Oh no, I can't wait." The agent says "No problem, thanks." They say "Can someone just call me later today?" The same happens at the specialist offer: "No... actually, could they call Wednesday instead?"
   - **Events:** `appointmentBooked,transferAvailable`: `CALLEE_YES, SPEECH_DONE, HUMAN_ASKED, CALLEE_NO, OTHER_TIME`. With nobody free, `appointmentBooked`: `CALLEE_YES, SPEECH_DONE, HUMAN_ASKED, SPEECH_DONE, CALLEE_NO, SPEECH_DONE, OTHER_TIME`. Each run again with `reschedules=1`.
   - **Machine does (verified, a1 to a4):**
     - With `reschedules=0`, it goes to `BACKTOBOOKING appt=False` (a1, a3). The booking stage reopens a visit they never asked to move.
     - With `reschedules=1`, the `OtherTime` else branch clears the visit. The agent asks "I'll call you back... does that work?", they say yes, and it ends `AGENTHUNGUP appt=False tent=False cbk=True human=False` (a2, a4). Their Tuesday visit is released without anyone saying so, and the specialist call becomes an agent call.
     - The same request said in one breath ("I can't hold, call me later") on hold ends `appt=True cbk=True human=True` (a6).
     - With no visit, the same two utterances get a callback offer (a5).
   - **Why:** `lastAsked = 0` after a decline sends every "another time" to the visit. But the last thing discussed was the call or the hold.
   - **Should do:** After a declined hold or specialist offer, a good caller hears "can someone call me later" as a callback request and leaves the visit alone. Moving the visit should need words about the visit (for example `lastAsked = 1` restored only for the guard, or `OtherTime` only from 1).
   - **Severity:** medium. With `reschedules=1` the result is a cancelled visit the person still expects.

2. **A callback they asked for is dropped when they decline the specialist or the hold before answering the time**
   - **Situation:** "Call me back tomorrow." The agent says "I'll call you tomorrow at 10, does that work?" They say "Actually, is there a real person I could talk to?" Nobody is free. "Can a specialist call you?" "Nah, no thanks." Or they are put on hold and say "No, never mind."
   - **Events:** `callbackAsked`: `SPEECH_DONE, HUMAN_ASKED, SPEECH_DONE, CALLEE_NO, SPEECH_DONE, BYE, CALL_ENDED`. Also `callbackAsked,transferAvailable`: `SPEECH_DONE, HUMAN_ASKED, CALLEE_NO, SPEECH_DONE, BYE, CALL_ENDED`.
   - **Machine does (verified, c1, c2):** It ends `AGENTHUNGUP cb=False`. The lead who asked to be called back is never called.
     - `OfferDeclined` keeps only `callbackConfirmed`, so a callback they asked for but had not yet said yes to is lost.
     - In the same spot, an unclear answer (c3) or just "bye" (c4) keeps `cb=True`, and a "yes" before the detour keeps it (c5, the round-4 fix).
     - So declining the extra offer loses more than never answering.
   - **Should do:** Declining the specialist should leave the callback they themselves asked for. This is round 4 #1 for a callback that was requested but not yet confirmed. The fix needs `callbackAsked` (or "a callback was on the table before this offer") in the `OfferDeclined` assignment.
   - **Severity:** medium. It is a lost lead who explicitly asked for a call, and the path is ordinary: they ask for a person before answering the time.

3. **"Not interested" keeps an unconfirmed visit and calls back, but only if they asked a third question first**
   - **Situation:** The read-back is "Does Tuesday at 5 work?" They ask about price, then warranty, then panels. The agent says "A specialist can call you about that, does Wednesday work?" They say "Nah, I'm not interested."
   - **Events:** `appointmentBooked`: `SPEECH_DONE, QUESTION, SPEECH_DONE, QUESTION, SPEECH_DONE, QUESTION, SPEECH_DONE, NOT_INTERESTED, SPEECH_DONE, BYE, CALL_ENDED`.
   - **Machine does (verified, b1):** It ends `AGENTHUNGUP cb=True tent=True`. The visit stays held and the person who said "not interested" gets a confirm call.
     - The same "not interested" after one question ends `cb=False tent=False` (b2).
     - The third question overflows into `ConfirmingCallback` (`Closing --> ConfirmingCallback : QUESTION`), and round 4 routed `NOT_INTERESTED` there to `OfferDeclined`.
     - Round 4 chose to keep the visit on the reading "not interested in waiting for a person". That reading cannot apply here: they never asked for a person, so the offer was the agent's own fallback.
   - **Should do:** "Not interested" during an unanswered read-back should release the slot and not call back, however many questions came first. `OfferDeclined` should apply only when the person had asked for a person (for example, route `NOT_INTERESTED` to `OfferDeclined` only after `HUMAN_ASKED`, or not when `lastAsked` came from the overflow).
   - **Severity:** medium. It calls someone who said "not interested" and holds a rep's slot for a visit nobody agreed to.

**Checked and found sound**
- No end state from the search breaks the stop, transfer, `appt`/`tent` or callback-flag invariants. That covers every combination of hand-off flags and every event order up to depth 11, which is the full reachable space.
- No reachable state gets stuck or runs the timer while the agent is speaking.
- `cancelTransfer` is on at every end reached after a hold that did not connect, and off at `Transferred`.
- A late `TRANSFER_CONNECTED` after a decline is still refused, because `notInterested` is set.
- A second `HUMAN_ASKED` after a decline starts a fresh transfer correctly.
- Not raised again: the round-4 judge's 1d and J1, and the shared `stillThereAsks` counter (ruled not real in round 2).
