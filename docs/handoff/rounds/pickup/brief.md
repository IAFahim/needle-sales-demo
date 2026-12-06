# Pickup machine: what you are testing

The file /home/claude/needle-sales-demo/scenarios/Pickup/PickupSm.puml is a StateSmith state machine for the first seconds of an outbound (or inbound) AI sales call (residential solar, US). It decides what answered the phone and what the agent does before the sales opening starts. The file's README is /home/claude/needle-sales-demo/scenarios/Pickup/README.md (events and variables are listed there).

When the machine reaches `ReadyForOpening`, a separate machine plays the opening disclosures (company, AI voice, recording, opt-out). Anything after that is out of scope.

Events come from the telephony layer and a speech classifier. Assume each event is delivered correctly when it happens; you are testing what the machine does with the sequences of events a real call produces, not whether the classifier is accurate. Any order of events is possible on a real line.

## StateSmith rules that decide behaviour
- An event not handled by the current state bubbles to its parent, then grandparent.
- A state line with a trigger and no action, like `LeavingMessage : PICKUP_TIMEOUT`, consumes the event (it does nothing and does not bubble).
- Guarded transitions are tried in order; the first true guard wins. An unguarded transition on the same event in a parent runs only if the child's did not handle it.
- `enter /` runs on entering a state.
- `<<choice>>` points are evaluated immediately.
- Pickup's `STOP`, `HANGUP` and `PICKUP_TIMEOUT` apply to every state inside Pickup unless a child consumes them.
- `SILENCE_TICK` is about 2 seconds of silence; `PICKUP_TIMEOUT` about 15 seconds of nothing settling.

## How to check a claim
A C# trace harness exists. To try a sequence, copy the folder /tmp/claude-0/-home-user/e1d4b014-ab5e-540b-8f17-1ecb75df19c5/scratchpad/trace/ to a new folder of your own under /tmp/claude-0/-home-user/e1d4b014-ab5e-540b-8f17-1ecb75df19c5/scratchpad/rounds/work-<yourrole>-<round>/ (delete its bin and obj), add `Check(...)` lines to its Program.cs and run `cd <folder> && dotnet run`. The project compiles the generated .cs straight from the repo.
