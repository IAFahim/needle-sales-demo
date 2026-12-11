# Trying to break Disclosures playing

Round 2 of the project (Dec 7) added three things from the open items, each with checks that failed on `main` (`5c99cc4`) and pass now:

| Change | Why | Checks |
|---|---|---|
| `HUMAN_ASKED` and `NOT_INTERESTED` leave the opening from any part, and Closing gets `humanAsked` or `notInterested` | the runtime dropped both, so the call went on to the pitch | `K2a` to `K2c`, `K2f` to `K2h` |
| `TALK_TIMEOUT` in `CallerTalking`: the machine plays the part again | the runtime decided what happened to an endless talker by telling the machine the caller had finished | `K2d`, `K2e`, `K2i` |
| `relayMode` comes from Pickup; a relay call waits through two talk-over timeouts | relay mode stopped at Pickup | `K4e`, `K4g` |

One session then played breaker and judge, one after the other (no subagent tool). The runtime search `RT.X1` ran 400,000 seeds of 80 steps and 100,000 of 200: nothing broken. In the default 50,000 seeds, 5,083 calls left the opening on a person asked for, 5,170 on "not interested", and 15,523 calls had a talk-over timeout.

| # | Attack | Ruling |
|---|---|---|
| 1 | A person asked for before the AI designation part: Closing offers a specialist callback before saying it is an automated assistant | not real for the machine: the plan makes a request for a person a global exit from any state. The offer line's words are the Mouth's (open item) |
| 2 | A relay operator first heard during the opening is dropped | not real now: Pickup decides what answered (open item) |
| 3 | Three short interjections from a relay caller run out the interruption budget | not real now: the same budget for every caller; relay turn-taking needs live tests (open item) |

No real hole was found in this machine. Full detail, with the exact replays, in [../Closing/rounds.md](../Closing/rounds.md) (round 9).

## Round 3 (Dec 11): odd callers

The odd-call simulator (`oddcalls/`, see `docs/handoff/11-odd-calls.md`) ran 50,000 calls through text to speech, Whistle, Needle and these machines. With a perfect ear (the right meaning for every turn), 31% of odd calls still went wrong, and most of it was this machine: it only listened for a stop, a person asked for and "not interested".

| Found by the simulator | Change | Checks |
|---|---|---|
| "Hold on" in the opening: the parts kept playing to an empty room | `OnHold`: the part stops, waits on the clock, plays again when they are back, ends as `CallerAway` after 2 minutes | `K7a` to `K7d`, `K7l`, `K7p`, `K7q` |
| A child or spouse goes to get the homeowner: the homeowner joined halfway through the notice, then got the pitch | `WaitingForLead`: the notice starts again from part 0 for the homeowner | `K7e`, `K7f`, `K7r` |
| "Wrong number" or "he passed away" in the opening was dropped: the dialer would call back | `WrongPerson`: polite close, and the dialer answer is `DoNotCallBack` | `K7g`, `K7m` |
| "Call me later" and "I'm driving" in the opening were dropped | `CallLater`: Closing asks for a callback time | `K7h`, `K7o` |
| "He's not home" in the opening was dropped | `LeadAway`: hang up, call back | `K7i` |
| A dropped line was treated as a hang-up: no callback | `LineDropped`: call back | `K7k`, `K7n`, `K7s` |
| Someone grieving got the pitch, or a transfer | `Upset`: a gentle close, no callback | `K7j` |

The runtime search `RT.X1` found one real hole on the way: under endless background noise the hold never ended, because the silence timer kept restarting. Holds now tick on the clock, and the runtime invariant knows a Disclosures tick is a hold tick.
