# Closing machine: what you are testing

The file /home/claude/needle-sales-demo/scenarios/Closing/ClosingSm.puml is a StateSmith state machine for the last seconds of an AI sales call (residential solar, US): every way the call ends. Its README is /home/claude/needle-sales-demo/scenarios/Closing/README.md (states, events, variables, waits, and the hand-off from the Pickup stage). Read both fully.

An earlier stage decides why the call is ending, sets the "why" flags and callBack, and starts this machine while the line is open. Anything before that (the pitch, the booking itself) is out of scope, except the hand-off: which flags the earlier stage sets, and Pickup's hand-off in /home/claude/needle-sales-demo/checks/Stages.cs.

Events come from the telephony layer and a speech classifier. Assume each event is delivered correctly when it happens; you are testing what the machine does with the sequences of events a real call produces, not classifier accuracy. Any order of events is possible on a real line. The runtime sends SILENCE_TICK after vars.waitMs of quiet in the current state, and never while waitMs is 0.

What matters most: the dialer reads callBack, stopRequested, appointmentConfirmed, callbackConfirmed, humanCallback and transferred after the call. A wrong value means calling someone who said stop, never calling back a booked lead who needs confirming, or a ghost appointment. Second: the agent's behaviour on the line (hanging up on a person, talking over them, stuck forever, ignoring a stop, looping).

## StateSmith rules that decide behaviour
- An event not handled by the current state bubbles to its parent, then grandparent.
- A state line with a trigger and no action, like `FinalGoodbye : QUESTION`, consumes the event.
- Guarded transitions are tried in order; the first true guard wins. A parent's handler runs only if the child's did not handle it.
- An internal behaviour with a guard (`State : EVT [g] / a;`) consumes the event only when the guard is true; otherwise the event bubbles.
- `enter /` runs on entering a state. A self-transition exits and re-enters (enter runs again).
- `<<choice>>` points are evaluated immediately, top to bottom.
- Unhandled events are ignored. End states outside Closing ignore everything.

## How to check a claim
A C# trace harness exists. Copy the folder /tmp/claude-0/-home-user/e1d4b014-ab5e-540b-8f17-1ecb75df19c5/scratchpad/closing-rounds/trace/ to a new folder of your own, /tmp/claude-0/-home-user/e1d4b014-ab5e-540b-8f17-1ecb75df19c5/scratchpad/closing-rounds/work-<yourrole>-<round>/ (delete bin and obj if present), add lines at the end of its Program.cs, and run `cd <folder> && dotnet run`. It compiles the generated .cs straight from the repo. Helper already there:
- `Cl("appointmentBooked,transferAvailable,reschedules=1", CE.CALLEE_YES, CE.SPEECH_DONE)` returns "STATE cb=.. appt=.. cbk=.. stop=.. xfer=.. human=..".
- `Check(name, got, want)` prints ok/FAIL. Print anything else with Console.WriteLine. Only look at your own lines in the output.
