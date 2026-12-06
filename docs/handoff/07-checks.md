# The checks

Every behaviour that was designed, attacked or fixed is pinned by a check: a sequence of events replayed through the generated C# machine, with the expected end state and outputs. 328 in all.

## Run them

```
cd checks
dotnet run
```

Each line starts `ok` or `FAIL`, then the check's name and what it got. About 3 seconds once built. `Checks.csproj` compiles every `scenarios/*/*.cs` (C# 9, .NET 10) plus `Program.cs` and `Stages.cs`, so a regenerated machine is picked up with no other change. Set `X1TIME=1` to print how long `C.X1` took.

| Scenario | Checks | Names |
|---|---|---|
| Disclosures playing | 1 | `D complete` |
| Pickup | 165 | `1` to `18b` (the first design), `R1.…` to `R5.…` (one block per break round, numbered by attack), `README 1` to `README 10` (the README click-throughs) |
| Closing | 162 | `C.…`, below |

## How a check is written

`Program.cs` is one top-level C# file. `Check(name, got, want)` prints `ok` when the two strings match.

Pickup helpers start a fresh `PickupSm`, set `inbound` and `voicemailAllowed`, dispatch the events and return a string:

- `Run(...)`: the end state only.
- `R(...)`: plus `cb=` (`callBack`).
- `Q(...)`: plus `pu=` (`pickedUpDuringMessage`).
- `F(...)`: plus `dead=` (`numberDead`).

Closing helpers:

- `Cl("flag,flag,name=n", events...)` sets the hand-off flags by name (a bare name is `true`, `name=n` sets an int, like `reschedules=1`), starts `ClosingSm`, dispatches the events and returns `STATE cb= appt= cbk= stop= xfer= human=`, with ` tent=True` and ` cancelXfer=True` added when on.
- `St(s)` keeps the state only. `Has(s, "cb=True")` returns the state plus that one part, so a check pins only what it is about and doesn't break when an unrelated output changes.
- `PC(vm, pickupEvents...)` runs Pickup, hands over with `Stages.ClosingAfterPickup`, and returns `PICKUPEND -> CLOSINGSTATE cb= stop=` (or `-> no closing`).

Example:

```
Check("C.B11 stop after confirming cancels",
      Has(Cl("appointmentBooked",CE.CALLEE_YES,CE.SPEECH_DONE,CE.STOP), "appt=False"),
      "ACKNOWLEDGINGSTOP appt=False");
```

## Closing check names

| Prefix | Count | What |
|---|---|---|
| `C.E` | 11 | each reason for closing (`WhyClosing`) |
| `C.B` | 30 | a booked appointment: read-back, goodbye, questions, silence, hang-ups |
| `C.K` | 7 | a callback asked for |
| `C.H` | 9 | asking for a person, transfers |
| `C.U` | 7 | hanging up, and what is still recorded then |
| `C.W` | 2 | the waits (`waitMs` in each state) |
| `C.P` | 7 | the hand-off from Pickup |
| `C.R` | 20 | break round 1 |
| `C.S` | 18 | break round 2 |
| `C.T` | 14 | break round 3 |
| `C.V` | 15 | break round 4 |
| `C.Z` | 21 | break round 5 |
| `C.X1` | 1 | the exhaustive search |

## `C.X1`: every event order, 8 deep

A breadth-first search over the real machine:

- **Starts:** 9 reasons (none, `stopAsked`, `justHangUp`, `appointmentBooked`, `appointmentBooked,reschedules=1`, `callbackAsked`, `humanAsked`, `callbackAsked,humanAsked`, `notInterested`) times 4 (with or without `transferAvailable` and an incoming `callBack`): 36 hand-offs.
- **Moves:** every event, except what the runtime can't send: no `SILENCE_TICK` while `waitMs` is 0, no `SPEECH_DONE` while the agent isn't speaking, no transfer news before a hold started.
- **Pruning:** a state already seen (the machine struct's bytes plus "was on hold") isn't expanded again.
- **After each step**, the run is also played to its end with nobody talking (ticks and speech-done only, up to 15 steps), and it fails if that gets stuck.
- 313,470 sequences, about 0.7 s.

It fails on the first broken rule and prints the event path, so a failure is a ready-made trace:

- a stop with anything still on (callback, visit, transfer)
- transferred with a callback or a cancel
- a visit both confirmed and unconfirmed
- the timer running while the agent speaks
- back to booking with a callback agreed
- at the end: a callback agreed, a specialist callback or an unconfirmed visit with `callBack` off
- at the end: "not interested" but called back about nothing, or called back about a confirmed visit only
- a hold that didn't connect but wasn't cancelled

During round 5 the breaker ran the same search 11 deep from 512 hand-offs (2.7 million paths). Depth 8 was kept so the checks stay fast.

## Adding a check

1. Change the `.puml`, then `ess r` in the scenario folder.
2. Add a `Check(...)` line in the right block of `Program.cs`. Name it with the block's prefix and the next number; for a break round, the round letter and the attack number (`C.Z2b`).
3. `dotnet run`. If an old check now fails, decide whether it failed on purpose. If it did, change its expected value and say why in the round notes. Several did after round 2 (`C.E5`, `C.H6`, `C.H9`, `C.W1`, `C.R3e`) and after round 5 (`C.V3a` to `C.V3e`).
4. Run `tools/clash.py <file.puml>`; it should print `[]` (see rule 4 in [03-tooling.md](03-tooling.md)).

## `Stages.cs`

The whole hand-off between stages, as one function per pair. `ClosingAfterPickup(p, out c)` copies `callBack`, maps Pickup's end to a Closing flag, and starts Closing, or returns false when no Closing is needed. New stages add a function here in the same style; the stage machines stay unaware of each other.
