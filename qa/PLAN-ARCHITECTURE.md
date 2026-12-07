# Plan data, question binding, and inquiry lanes

## Separation

- **StateSmith state** records what the call actually did. The existing Pickup, Disclosures and Closing graphs still own the call. A valid planning question is accepted only in an eligible post-disclosure lane. A state or path change takes away the old question.
- **Plan revision** carries caller time zone and a list of typed availability slots. A slot is a purpose, an ID, and an offset-qualified instant. Each plan is validated against IANA time-zone data. Changing the plan clears the question and proposal; an earlier revision cannot be reactivated. Changing caller time zone in the middle of a replay is rejected because the caller's local reference date has not been reverified. Start a fresh replay context for a different client or time zone.
- **Question receipt** ties the currently asked purpose to the plan revision. “Friday” means battery inspection, full assessment, or callback only if that purpose is currently being asked. The first `plan` or `question` step activates planning for subsequent steps. An explicit receipt requires a matching question and revision. Unscoped input defaults to the current question in the sequential offline CLI. A live asynchronous adapter would carry both IDs from capture.
- **Proposal** can include a grounded day or unambiguous time. Offering slots and picking an exact candidate slot are both read-only. Times with nonzero seconds require second precision, such as `15:00:30` or `3:00:30 PM`. An ambiguous local time can match two different instants during a DST fold, so selection requires clarification. Text, WAV, plan files, and fixture steps cannot authorize calendar or telephony effects.
- **Inquiry** projects bounded facts into separate topics: fire safety, active hazard, EV count, room count, and a second garage. An unsupported or conflicting number is not a household fact. An active hazard exits the sales path; a hypothetical safety question calls for expert verification, not an assurance. No electrical or power-sizing guidance is produced.
- **Safety** has priority over plan scopes and specialists. A finalized confirmed stop clears pending data even if it arrives on an obsolete receipt. Unresolved safety cues hold the call; a review hold is not recording a confirmed opt-out.

## Models

Use Whistle to produce a final transcript and its quality, then run a global safety classifier before a narrowly scoped language adapter. The state machine selects the question purpose, not the model. Different small models may be plugged in behind that typed proposal interface if they beat a frozen, independently labeled evaluation for the purpose. One segment does not require loading every specialist. An uncertain outcome asks for clarification or goes to review, rather than inferring missing authority. The present runnable CLI uses the original pinned models and small deterministic weekday/time/inquiry extractors where supported; it does not ship several newly trained models or an MCP adapter.

## Run

```sh
dotnet build scenario/ScenarioCli.csproj -c Release -p:NeedleRoot=/path/to/needle-cs
cli=scenario/bin/Release/net10.0/ScenarioCli.dll
dotnet "$cli" plan-checks
dotnet "$cli" inquiry-checks
dotnet "$cli" run --case qa/plan-scenarios/prompt-bound-friday.json --needle /path/to/needle3.cact
dotnet "$cli" run --case qa/plan-scenarios/revision-rollover.json --needle /path/to/needle3.cact
python3 qa/plan_integration_check.py "$cli" --needle /path/to/needle3.cact --whistle /path/to/whistle.cact
```

`plan` and `question` steps are explicit trusted rehearsal inputs. No optional flags expose raw utterances, paths, or evidence spans by default. `--show-input` is available for debugging synthetic fixtures. Structured plan labels, slot times, and bounded inquiry counts remain visible in the trace.
