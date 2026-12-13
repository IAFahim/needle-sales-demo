# Opening

The first turns after Pickup hands over a live person: is this the lead, who we are and why we call, is the caller the homeowner, and are they still with the utility. It replaces the disclosures in the linked call, because the call is now a synthetic simulation: an LLM salesperson says the lines from its prompt, Needle labels the homeowner's turns, and this machine picks the next step.

Made by `ess r` (StateSmith 0.22.2): `OpeningSm.cs`, `OpeningSm.md` and the simulator `OpeningSm.sim.html`. No picture yet.

## The questions

`vars.question` says which question is open (0 means none), so a heard turn is read against the question just asked. One question per line: the old "You're the homeowner and still with PG&E, correct?" was two questions, so a single yes answered both.

| # | State | The line, in short | Yes | No |
|---|---|---|---|---|
| 1 | `ConfirmingName` | "Hi, is this Sam?" | `Introducing` (name confirmed) | `AskingForLead` the first time, `WrongPerson` after that |
| 18 | `AskingForLead` | "Is Sam around?" or "Does Sam handle the electric bill?" | back to `ConfirmingName` ("Sorry, is this Sam?") | `WrongPerson` (polite close, call back kept) |
| - | `Introducing` | who we are and why we call; not a question | | |
| 2 | `AskingHomeowner` | "You're the homeowner, correct?" | `AskingUtility` | `NotHomeowner` |
| 3 | `AskingUtility` | "And you're still with PG&E?" | `OpeningDone` | `NoUtility` |

Someone else answering ("No, it's her dad", "this is his wife", "Its herr dadddd") is a No at the name check, so the call asks for Sam once instead of hanging up. A reply like "yeah, hold on, let me get her" goes back to the name check; "no, she's at work, try tomorrow" is a call back.

A greeting back ("Hello, uh, hi") is not a yes: the question is asked once more. A yes with a misheard name ("yeah, it's similar" for "it's Sam") is a yes, because Needle only labels the yes and never checks the name.

## Each question

- `SPEECH_DONE` starts the answer wait (4.5 s, or 13.5 s on a relay call), as in Closing: `waitMs` is 0 while the agent speaks.
- `GREETING`, `UNCLEAR` or `NUMBER`: asked once more (`maxReasks` 1). The re-ask is a short follow-up on the one question ("Sorry, is this Sam?"), never the whole opener again. A second one ends in `CouldNotConfirm`, which keeps the call back and records the question in `unconfirmed`.
- `REPEAT`: said again, up to twice, without using up the re-ask. A third ends in `CouldNotConfirm`.
- `PURPOSE` ("what is this call about?", "how do you know that?"): answered in a line, then the same question is asked again, up to twice in the opening (`maxPurposes` 2); it does not use up the re-ask.
- `CALL_BACK_LATER` ("can you call me later?"): `CallBackLater`, a polite close that keeps the call back.
- `SILENCE_TICK` after the wait: asked once more; a second silence ends in `NoAnswer`.
- Talk during `Introducing` moves nothing.

## Global exits

From any point in the opening:

| Event | Ends in | Closing then |
|---|---|---|
| `STOP`, `DO_NOT_CALL` | `StopRequested` | acknowledges the stop |
| `NOT_INTERESTED` | `NotInterested` | polite close, no call back |
| `HUMAN_ASKED` | `HumanAsked` | offers a person |
| `HANGUP` | `HungUp` | no Closing; call back later |
| `RENTER` | `NotHomeowner` | polite close, no call back |
| `NO_UTILITY` | `NoUtility` | polite close, no call back |
| `CREDIT_UNDER_650` | `CreditTooLow` | polite close, no call back |
| `BILL_UNDER_100` | `BillTooLow` | polite close, no call back |
| `BILLS_BEHIND` | `BillsBehind` | polite close, no call back |

The four not-suitable events (`NO_UTILITY`, `CREDIT_UNDER_650`, `BILL_UNDER_100`, `BILLS_BEHIND`) are sent by the salesperson when the caller says so, whatever was asked (`ConversationFlow.SalespersonReports`).

`WrongPerson` and `CouldNotConfirm` get the plain polite close and keep the call back. `NoAnswer` just hangs up. `OpeningDone` hands the call to [Qualify](../Qualify/README.md). The links are in `checks/CallLinks.cs` and the turn-by-turn driver in `checks/ConversationFlow.cs`.
