# Soler

Password-protected solar-call role-play. Type a reply, upload a WAV, or use **Record voice** and **Stop & send** to submit up to 30 seconds from a microphone. The server runs the [PR 10](https://github.com/IAFahim/needle-sales-demo/pull/10) voice boundary and linked StateSmith call. The turn trace shows the actual model pass outcomes, the accepted observation, the transition, and the reply source.

The synthetic booking step supports Tuesday and Wednesday, exact Pacific times, home visits and Google Meet, and a fixed example email. Its effects remain inside the simulator. The Listen button uses the browser's speech synthesis.

The [realtime voice runner](realtime/README.md) adds automatic microphone turns with Silero or Fish, optional Windows GPU speech recognition, local clip review, a separate password-protected public listener, voice selection and [MCP benchmarks](realtime/README.md#agent-tests-via-mcp).

## Run

Run on the machine that hosts the tunnel connector. Use the .NET 10 SDK, a compatible `needle-cs` source checkout, and the pinned Needle 3 and optional Whistle archives. The launch script defaults to this checkout if it contains PR 10 or to a sibling `needle-sales-pr10` directory. `SOLER_SOURCE`, `NEEDLE_SOURCE`, and `DOTNET_BIN` override those defaults.

```sh
bash web/run-local.sh
```

The origin listens on `http://localhost:8874`. The login password is read from `~/.local/state/soler/password`, or from `SOLER_PASSWORD_FILE`, with the file kept private to the service user. Signed-in transcripts live in memory until the session expires or the service restarts. Use fictional caller details and WAV files.

Set `SOLER_LLM_URL` to the LLM PC's private OpenAI-compatible base URL ending in `/v1` and `SOLER_LLM_MODEL` to the ID served by that endpoint. Set `SOLER_LLM_KEY` through the service's private environment if the model server requires one. The adapter can choose an acknowledgement and offer a yes/no interpretation at selected low-risk questions. The state machine selects the next question and locked script. If the LLM is unavailable, the app continues using the script and records the failed or skipped call in the turn trace.

On the current host, `soler-web.service` serves the Release build and `soler-llm.service` forwards MiniCPM through SSH to loopback port 18874. The model settings are in `~/.local/state/soler/llm.env`. Check both services with `systemctl --user status soler-web.service soler-llm.service`.

## Replay a local call

With the app running, use the Python 3 runner to create a separate session and replay the checked-in examples.

```sh
python3 web/replay.py
python3 web/replay.py --case web/basic-cases.json
python3 web/replay.py --url http://localhost:8875 --case path/to/cases.json > trace.jsonl
```

`basic-cases.json` holds everyday calls that must never go wrong: "thank you" or "hi" before an answer, "what?", a moment to think, two unclear answers in a row, a roof described in words, and a booking in plain speech. Run it after any change to `Call.cs` or `Courtesy.cs`.

Small talk is handled in `Courtesy.cs`. A turn that is only small talk ("Thank you.", "Hi, how are you?") gets a short reply and the same question, and it doesn't use up a retry. Small talk around an answer ("Yes, thank you.") is taken off before the answer is read. "No thanks" is never treated as small talk. Each question also gets one spare re-ask on top of the scenario machine's one, so a caller is asked three times before the call ends.

Spoken turns go through the same rules. `spoken-cases.json` speaks its lines with ffmpeg's flite voice and replays them as WAVs (the server must be running, and nothing leaves the machine):

```bash
python3 web/spoken_cases.py              # slt voice; the expectations are written for it
python3 web/spoken_cases.py --voice rms  # harder voice, for a look at what Whistle mishears
```

Whistle often wraps a whole turn in quotation marks, as in `"Thank you."`. The speech boundary sends a quoted turn to review, and before this change that ended the call. `Call.cs` now reads the words without the marks. A stop, a decline or anything that still needs review ends the call as before. Small talk gets its usual reply. Anything else is asked again ("Sorry, just to be sure, was that a yes?") and is never taken as an answer. A turn the speech reader can't settle is re-asked in different words, and after five in a row on one question the call ends kindly instead of looping. When a weak transcript still reads plainly as "Are you a robot?", "What's a True-Up?" or small talk, Emma answers that while asking again; the turn still never counts as an answer.

Booking takes answers in any order and in full sentences: "Tuesday at 4 PM over Google Meet" fills all three steps, "How about six?" while choosing a day is kept for the time question, "Not Tuesday" picks Wednesday, and "Actually, Tuesday" changes the day after it was set. "Neither works" or "Do you have Thursday?" gets the two days offered again, "Wednesday afternoon" picks 4 PM, "morning" picks 10 AM, and "whichever" or "doesn't matter" picks for the caller and says which.

Described answers count at the later questions too: "it needs some repairs" is a no on the roof, "hardly any" a no on shade, "I'm a little behind" a no on the bills, "I think it's around 700" a yes on credit, "not right now" a no on the battery, "we're thinking about one" a no on the EV, and "not in winter" a no on whether the panels cover the bill. "I'd rather not say" at the credit question is told the number isn't needed. "No, more like 800" is read as an amount, not as "no more", and is asked again rather than ending the call when the audio is weak.

Plain questions get an answer and the same question again, without using up a retry: "How did you get my number?", "Is this a scam?", "What company is this?", "Why do you need to know?", "Who wants to know?", "What's this regarding?". "I'm driving" or "bad time" ends kindly with a callback noted, "Thanks, bye" or "goodbye" gets a goodbye instead of the question again, "I gotta go" notes a callback, and a plain "thank you" still never ends the call, and "Can you speak up?" or "bad connection" repeats the question. After "A best guess is fine", "I think so" or "probably not" is taken as the answer; a third "not sure" ends the call with "I need that detail to check the fit" rather than "I'm having trouble following". A hedge that still names the answer is taken as a best guess too: "I think it's shingle? Not totally sure" moves on to the roof condition. A correction such as "Sorry, I meant no, we don't have solar" is read as the new answer, and "Wait, actually it's my mom's house" closes kindly for homeowners only. Longer, chattier answers are read for what they say: "Yeah this is Sam, who's calling?" confirms the name and answers the question; "uh-huh" and "Yeah, go ahead" or "That's me, what's up?" confirm the name without asking again, while "huh?" repeats the question; "it's like 250, maybe 300" is over $150, "summer it's like 300, winter 100" averages to over $150, "the usual asphalt shingles, like every other house" is a shingle roof, a roofer's "another fifteen years in it" is a good roof, "the front gets sun pretty much all day" is not much shade, and "somewhere in the seven hundreds" clears 650 without the exact score. A score with a trailing hedge ("around 680 last I checked", "700 give or take") is read as the score. A turn that talks about calls or asks "what if" still ends the call as before. At booking, "Tuesday I have the dentist, so Wednesday I guess" books Wednesday, "either is fine" takes Tuesday, and "Can you just call me?" is told that only a home visit or Google Meet is offered, with a home visit suggested. A True-Up amount said in a longer answer ("something like eight hundred dollars") is read as the amount, instead of skipping ahead to booking as if it were unknown. Amounts in the thousands count too ("Easily, it was 2,400 last year"). At the read-back, "Can we do Wednesday instead?", "make it 4 instead of 2" or "I'd rather do a home visit" changes the booking and reads it back again, "Perfect, thanks" confirms, "let me talk to my wife first" books nothing and notes a callback, a real email address is not taken, and "Wait, what's the email again?" or "Can you spell the email?" reads the booking back again. "Why do you need my credit score?" or "Is this a credit check?" is told nothing is checked or pulled in this simulation before the credit question again. Mid-call, "Is this going to cost me anything?" and "I'm not buying anything" are told nothing is bought or charged, and the question stays the same instead of "I'm not buying anything" counting as a no. "How much does solar cost?", "How long is this going to take?" and "What was the question?" get a short answer and the same question again. "I'm busy Wednesday" no longer books Wednesday: Emma offers Tuesday instead, and when neither day works she notes a callback rather than asking again. "We have solar for the water heater" or "a solar pool heater" is not solar panels, so it counts as no solar; "20 panels and a solar water heater" still counts as panels. When the caller doesn't know the bill ("I don't know, my wife pays the bills") or the True-Up amount, Emma says that's fine before the next question instead of moving on without a word. Naming another utility ("Edison.", "SMUD") is a no to PG&E, and "Is Edison okay?" is told the program is only for PG&E customers. "A big oak tree in the back" means shade, "always on time" means the bills are current, and "pretty good" or "excellent" credit is a yes to 650 while "pretty bad" is a no. When a clear sentence still doesn't answer the question, Emma asks again with "Just to check," rather than "Sorry, I didn't quite catch that." "Yes, but I'm kind of busy, make it quick" confirms the name and Emma says she'll keep it quick, while "Yeah, I'm busy, call me back later" notes a callback. At booking, "whenever works" or "I'm flexible" takes Tuesday, and "What days do you have?", "What times do you have?" or "Which one do you recommend?" gets a straight answer instead of "Sorry, I didn't quite catch that." At booking, a limit picks the offered time that fits: "only after 5" is 6 PM, "before noon" is 10 AM, "after lunch" is 4 PM, and "after 7" is told which times there are. A polite "if possible" or "if that works" no longer ends the call. Without a local model (`SOLER_LLM_URL` unset), every other answered question now opens with a short scripted "Got it.", "Thanks." or "Okay." so the questions don't come back to back like a form; with a model configured, it still picks the acknowledgement.

One turn can answer several questions: "Yes, and we're with PG&E" answers the homeowner and utility questions, and "Yes, shingle, in good shape, and full sun all day" answers three roof questions. Only plain statements carry ahead ("we own them", "no solar yet", "it's a shingle roof"); a bare yes never answers a later question, and anything the call doesn't recognise leaves the turn to be read as before.

A file can describe one case or a list of cases. Give each case a `name` and `turns`. Each turn has either `text` or a `wav` path relative to the case file. Use `--case -` to read JSON from stdin, with WAV paths relative to the working directory.

```json
{
  "name": "Confirm the lead",
  "turns": [
    {"text": "Yes, this is Sam.", "expect": {"after": "Opening.ASKINGHOMEOWNER"}},
    {"text": "Please do not call me again.", "expect": {"applied": "Stop", "ended": true}}
  ]
}
```

Optional expectations are `label`, `reason`, `modelPasses`, `applied`, `before`, `after`, `fallback`, `ended`, and `replyContains`. Each output line contains the actual turn trace and any failed expectations. The process exits nonzero on failures. The runner uses the same password file as the app and accepts a different location with `--password-file`.

## Cloudflare

The dedicated `soler-web` tunnel publishes `soler.iafahim.tech`. Its locally managed configuration at `~/.local/state/soler/cloudflared.yml` routes that hostname to `http://127.0.0.1:8874`. The user service `soler-cloudflared.service` runs the connector. The proxied CNAME for `soler` points to this tunnel. [Cloudflare tunnel routing](https://developers.cloudflare.com/tunnel/concepts/routing/).

```sh
cloudflared tunnel --config ~/.local/state/soler/cloudflared.yml ingress validate
systemctl --user status soler-cloudflared.service
```

Confirm the public URL shows the password form in a fresh browser session, rejects a wrong password, opens the simulator with the configured password, and produces an actual turn trace.
