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
