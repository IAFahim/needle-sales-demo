# Round 3 verdicts (judge-3)

All work is in `closing-rounds/judge-3/`. Nothing under `/home/claude/needle-sales-demo` was edited.

**Setup**
- `judge-3/Closing/` is a copy of the repo `scenarios/Closing`. The repo `.puml` is byte-identical to `ClosingSm.r2.puml`.
- `judge-3/checks/` is a copy of the repo checks. In `Checks.csproj`, Pickup and DisclosuresPlaying still compile from the repo. Closing compiles from `$(ClosingCs)`, which defaults to `../Closing/ClosingSm.cs`. Run it with `dotnet run -p:ClosingCs=../fixed/ClosingSm.cs` to test the fix.
- `judge-3/trace/` has breaker-3's `BRK3` lines and my own `JDG3` lines, and takes the same `ClosingCs` switch. Outputs are in `base-traces.txt`, `fixed-traces.txt` and `alt-traces.txt`.

**Generator**
- I reused `judge-2/sstool` (StateSmith.Cli 0.22.2, `DOTNET_ROLL_FORWARD=Major`). It writes output only under a terminal, so I ran it as `script -qec "ss.cli run --here -b --no-ask" /dev/null`.
- Since round 2, the repo `ClosingSm.cs` has been post-processed from a class to a struct: a header comment, `class` changed to `struct`, and `vars = new Vars()` plus the constructor replaced by `public Vars vars;`.
- I regenerated the unchanged `.puml` and applied those same three edits (`judge-3/gen0`). The result is byte-identical to the repo `.cs`. I applied the same edits to the fixed machine's `.cs`.

**Results**
- Base: 277 of 277 checks pass (`base-checks.txt`).
- Fixed machine (`judge-3/fixed/ClosingSm.puml`, `.cs`, `.md`, `.sim.html`): 290 of 290 pass (`fixed-checks.txt`). That is the 277 existing checks plus 13 new ones, `C.T1a` to `C.T5`, placed before `C.P1`.
- No existing check needed a new expected value.
- On the base machine, 12 of the 13 new checks fail (`base-checks-new.txt`). `C.T2c` passes on both machines on purpose: it pins the behaviour that has to stay the same.

I ran every attack through the trace harness. Every end state the breaker reported matched my run (`base-traces.txt`).

## The design question: `lastAsked` or patching each guard

Attacks 1 to 4 have one root cause: a "yes", "no" or "another time" in the goodbye is matched to a question by guessing from the dialer flags. The flags cannot answer that question.
- `JDG3 F1` (callback asked, two other times, closed) and `JDG3 F2` (stage set `callBack`, plain close) reach `WaitingForBye` with identical flags: `cb=True` and everything else false.
- A "no" means "don't call me" in F1 and nothing in F2.

I built both designs and ran the same checks and traces against each.

| Version | `.cs` `if` | `&&` | `\|\|` | decisions | `.puml` guards / `&&` / `\|\|` | new checks failing |
|---|---|---|---|---|---|---|
| base (repo) | 53 | 8 | 14 | 75 | 26 / 4 / 5 | 12 of 13 |
| **`lastAsked` (chosen, `judge-3/fixed`)** | 55 | 14 | 10 | **79** | 29 / 7 / 5 | **0** |
| guards patched from flags (`judge-3/alt-patch`) | 55 | 22 | 16 | 93 | 29 / 11 / 8 | 2 (`C.T1c`, `C.T3c`) |

- The patched-guard version needs `callbackAsks > 0` and `!humanCallback` as stand-ins for "a callback was offered last", and it is still wrong in two places.
- **A yes after declining the hold confirms the visit (`JDG3 A1g`).** "One moment, I'll connect you." "No, forget it." "OK, we'll call to confirm your Tuesday visit. Bye." "Yes, bye." The patched version ends `appt=True`. The person never said yes to the read-back.
- **A second "no" after declining the callback cancels the slot (`JDG3 A1h`, `A1d`).** "Can a specialist call you?" "No, that's OK." "No problem, thanks for your time." "No..." The patched version cancels the booked slot, and in A1d a confirmed visit.
- **Verdict: `lastAsked` is smaller** (79 decision points, against 93) **and clearer**. Each goodbye guard reads as "what did we ask last, and is it still open". The cost over the base is 4 decision points and 3 one-word assignments.

`int lastAsked` means: 0 nothing open, 1 the read-back, 2 a callback time or a person.
- **Where it is set.**
  - `ConfirmingAppointment` sets it to 1 on entry.
  - `ConfirmingCallback` and `Transferring` set it to 2 on entry. A "bye" on hold goes to "a specialist will call you back", so the hold counts as the callback offer.
  - Each "no" to a callback sets it back to 0. A later stray "yes" or "no" then does nothing.
- **Why the guards still check other flags.** The yes and no handlers also check that the asked-about thing is still open (`appointmentTentative`, `appointmentConfirmed` or `callBack`). A stop, "not interested" or a "no" to the read-back then needs no extra reset.

## Verdicts

1. **"No thanks" to the specialist callback, or "no, forget it" on hold, cancels the booked appointment**
   - **Verdict:** REAL
   - **Why:** I ran the traces: BRK3 1a, 1b, 1c and 1f end with `tent=False cb=False`, so the dialer releases a slot the person never turned down. The same "no" after a confirmed visit keeps it (1d), and on the base machine a second "no" or a "no don't bother" after a confirmed visit cancels it too (`JDG3 A1d`, `A2c`). Asking for a real person during the read-back and then declining the wait or the specialist call is common, and a human caller would keep the visit and still call to confirm it.
   - **Fix:** A "no" to a callback or to holding turns off only the callback:
     ```
     ConfirmingCallback --> PoliteClose : CALLEE_NO / notInterested = true; callBack = appointmentTentative; humanCallback = false; lastAsked = 0;
     Transferring --> PoliteClose : CALLEE_NO / notInterested = true; callBack = appointmentTentative; humanCallback = false; lastAsked = 0;
     Transferring --> PoliteClose : NOT_INTERESTED / notInterested = true; callBack = false; humanCallback = false; appointmentTentative = false;   (unchanged, split out)
     ```
     - Dropping `appointmentTentative = false` from the callback "no" is safe. The one path where that line had an effect is a rejected read-back time (`reschedules=1`), and that path already clears the flag on its way into `ConfirmingCallback` (`JDG3 A1e` still ends `tent=False cb=False`).
     - `notInterested = true` only gates a late transfer connect. The dialer does not read it.
     - Verified: 1a, 1b, 1c and 1f now end `cb=True tent=True`, and 1d, A1c and A1d keep `appt=True`.
     - Checks: `C.T1a`, `C.T1b`, `C.T1c`.

2. **A "no" in the goodbye is ignored when nothing is confirmed, so they get called back**
   - **Verdict:** REAL
   - **Why:** I ran the traces: BRK3 3a to 3d end `cb=True`, and 3a and 3b also keep `human=True` after "nah, don't bother". "Not interested" in the same spot clears it (3f). "Never mind, bye." "A specialist will call you back." "Nah, don't bother." is an ordinary exchange, and a human would cancel that callback. 3e (a "no" after a plain goodbye that offered nothing) is not a hole and stays as it is.
   - **Fix:** Answer the "no" against `lastAsked`, so that it acts on the right thing:
     ```
     Goodbye --> PoliteClose : CALLEE_NO [lastAsked == 1 && (appointmentConfirmed || appointmentTentative)] / appointmentConfirmed = false; appointmentTentative = false; notInterested = true; callBack = false;
     Goodbye --> PoliteClose : CALLEE_NO [lastAsked == 2 && callBack] / callbackConfirmed = false; humanCallback = false; notInterested = true; callBack = appointmentTentative; lastAsked = 0;
     Goodbye --> PoliteClose : NOT_INTERESTED [appointmentConfirmed || callbackConfirmed || appointmentTentative] / (the old clear-everything action, unchanged)
     ```
     - Verified: 3a to 3d now end `cb=False human=False`, and 3e still ends `cb=True`.
     - A "no" after the callback was declined is ignored (`JDG3 A2d`), and so is a "no" after a stop (`A2e`).
     - `C.R1` (an "actually no" after confirming cancels it) still passes.
     - Checks: `C.T2a`, `C.T2b`, `C.T2c`.

3. **A late "yes" to the callback time confirms the visit and loses the specialist callback**
   - **Verdict:** REAL
   - **Why:** I ran the traces: BRK3 4a, 4b and 4d end `appt=True cb=False`. That is a visit the person never confirmed (a ghost appointment), plus a callback they agreed to that is never made. "Yes, Friday afternoon works" after the time has been moved is common.
   - **Fix:**
     ```
     Goodbye : CALLEE_YES [lastAsked == 1 && appointmentTentative] / appointmentTentative = false; appointmentConfirmed = true; callBack = false;
     Goodbye : CALLEE_YES [lastAsked == 2 && callBack] / callbackConfirmed = true;
     ```
     - Verified: 4a, 4b and 4d now end `tent=True cbk=True cb=True human=True`.
     - `C.R7a` (a late yes after a muddled read-back confirms it) and `C.S3c` still pass.
     - 4c (a "bye" during the read-back, then "yep") still confirms the visit. The README says so on purpose ("A yes during the goodbye still confirms it"), so I left it.
     - Checks: `C.T3a`, `C.T3b`, `C.T3c`.

4. **Moving the specialist callback sends them back to booking, or cancels the booked visit**
   - **Verdict:** REAL
   - **Why:** I ran the traces: 2a and 2c end `BACKTOBOOKING`, and 2b and 2d end `tent=False appt=False`. `JDG3 A4a` shows that on the base machine a *confirmed* visit is also sent back to booking when only the callback moves. "Can they call Wednesday instead?" is routine, and a human would move the call, not the visit.
   - **Fix:** Only the read-back can move the visit. Every other "another time" moves or starts a callback:
     ```
     Goodbye --> OtherTime : OTHER_TIME [lastAsked == 1 && (appointmentConfirmed || appointmentTentative)]
     Goodbye --> ConfirmingCallback : OTHER_TIME [!stopRequested && (callbackConfirmed || callbackAsks < maxCallbackAsks)] / callbackConfirmed = false;
     OtherTime --> BackToBooking : [reschedules < maxReschedules] / appointmentConfirmed = false; appointmentTentative = false; reschedules += 1;
     OtherTime --> ConfirmingCallback : else / appointmentConfirmed = false; appointmentTentative = false;
     ```
     - `callbackConfirmed ||` in the second guard keeps today's behaviour, where a confirmed callback can still move. See the unranked note below.
     - Verified: 2a and 2c now end in `CONFIRMINGCALLBACK tent=True`, 2b and 2d end `tent=True cbk=True`, and A4a keeps `appt=True`.
     - `C.B20`, `C.R5`, `C.R5b`, `C.R7b`, `C.S7a` to `C.S7c` and X8 (`JDG3 A4e`, still swallowed) are unchanged.
     - Checks: `C.T4a`, `C.T4b`, `C.T4c`.

5. **A transfer from a confirmed callback leaves `callbackConfirmed` on beside `transferred`**
   - **Verdict:** REAL (low)
   - **Why:** I ran the traces: 6a ends `xfer=True cbk=True`, while the late-connect path ends `cbk=False` (6b). The two connect paths disagree, and the dialer would place a bot call about something a rep already handled. "Call me Thursday... actually, is anyone there now?" happens on its own, without any race.
   - **Fix:** Make the normal connect clear what the late connect already clears:
     ```
     Transferring --> Transferred : TRANSFER_CONNECTED / transferred = true; callBack = false; humanCallback = false; callbackConfirmed = false; cancelTransfer = false;
     ```
     - Verified: 6a now ends `cbk=False`.
     - Check: `C.T5`.

6. **A "no" earlier in the call makes the machine refuse the rep it later asked for**
   - **Verdict:** NOT REAL
   - **Why:** I ran the traces: 5a and 5b stay `CONFIRMINGCALLBACK`. But on hold itself the connect is always taken. `Transferring --> Transferred` has no `notInterested` guard, so a rep who answers within the hold gets the call.
     - The refusal needs a connect that crosses the cancel after the 20 s give-up. The round-2 judge already called that a sub-second race. Here it also needs an earlier "no" followed by a change of mind.
     - That is too rare to count.
   - **Optional hardening:** `Closing --> TransferOk : HUMAN_ASKED / notInterested = false;`. I checked it in `judge-3/alt-hardening`: 290 of 290 checks pass, 5a and 5b end `TRANSFERRED`, and a late connect after "no, forget it" on hold is still refused (A1f). It is **not** applied in `fixed/`.

**Unranked note: moving a confirmed callback has no cap**
- **Verdict:** NOT REAL.
- **Why:** Each round needs the person to ask for another time again. Nothing loops on its own, and an accommodating human would also keep moving the call.
- **What a cap would cost:** a third "actually, later" would be swallowed, and the dialer would keep calling at the time they just moved away from. That is worse than the uncapped loop.
- **In the fix:** the guard `callbackConfirmed || callbackAsks < maxCallbackAsks` keeps today's behaviour on purpose. An *unconfirmed* callback past its cap is still swallowed (X8).

**Seen by the judge, not ranked or fixed (for round 4)**
- **"Not interested" on hold or at the specialist offer keeps a confirmed visit** (`JDG3 X1`, `X2`: `appt=True`). The same words in the goodbye cancel it (`X3`, `C.B19`). The reason is that `Transferring` and `WaitingForAnswer` "not interested" clear `appointmentTentative` but not `appointmentConfirmed`. Whether "not interested" at the hold means the visit or the wait is a matter of taste, so I left it.
- **README updates needed with this fix:**
  - Add `lastAsked` to Variables.
  - `Transferring` row: "'no' on hold closes with no callback, but a booked slot stays and gets its confirm call".
  - `appointmentTentative` row: it is set from the read-back on, and a "no" to a callback or to holding leaves it.
  - Click-through 7 is unchanged.

**Files**
- `judge-3/fixed/ClosingSm.puml`, `ClosingSm.cs` (struct form), `ClosingSm.md`, `ClosingSm.sim.html`
- `judge-3/checks/Program.cs` (`C.T1a` to `C.T5`) and `Checks.csproj` (`ClosingCs` switch)
- `judge-3/trace/Program.cs` (`BRK3` and `JDG3` lines)
- `judge-3/alt-patch/` (the patched-guard design, kept for comparison)
- `judge-3/alt-hardening/` (the optional fix for attack 6)
- Results: `base-checks.txt`, `base-checks-new.txt`, `fixed-checks.txt`, `base-traces.txt`, `fixed-traces.txt`, `alt-traces.txt`

REAL: 5 of 6
