# Round 10 findings

52 of 60 calls broke: 11 critical, 23 high, 17 medium, 1 low. By first failing stage: needle 29, asr 11, closing 6, signals 2, pickup 2, middle stand-in 2.

## Fixed this round

- **Emergencies at low quality:** overdose ("swallowed the whole bottle", "took a bunch of pills", "gave my dog to my brother") and stroke signs ("face drooping", "slurring", "arm went limp", "get her to the ER") now read as Distress, also below the speech-quality floor.
- **False deaths:** "book the damn visit" heard as "buried the damned visit", and a child's "she's not here ... when she's gone", no longer read as a death.
- **Changes of mind:** "on second thought, let's not do Tuesday", "cancel the Tuesday visit", "I never said it works" and "that was sarcasm" take back a yes. "I just live for these calls" is no longer a yes.
- **Other times:** another time zone ("Pacific time", "back east"), "any day but Tuesday", "I bowl on Tuesdays", "five in the morning", "five or nothing" now ask for another time, not the offered one.
- **Stops:** "strike this house from your dialing sheet", "already told ya, quit callin'" (garbled), and Spanglish "put me in the D N C" now stop. "If I say stop, do you take me off the list?" is a question, not a stop.
- **Requests for a person:** "do what your boss says" and "don't hand me off to some human" no longer transfer.
- **Pickup:** "Detective Ruiz, county police, who is this?" is someone other than the lead.
- **Questions:** "is the visit still on (or not)?", "am I booked?", "did you book the visit?", "is this a sales call, yes or no?", "what number will they call from?" are questions, not Hold, Hello or No. "What day did you say?", "who was this again?", "I lost you" ask for a repeat.
- **Holds at the read-back:** a yes during a hold now repeats the read-back once per hold, with or without a silent tick first (check K8c and RT9.C3 changed on purpose; RT10.C1 and RT10.C2 added).
- **Agent lines:** the answer after the goodbye no longer opens with "Sure." and says it is an AI assistant. The stop acknowledgement and the answer after a stop now say that no visit is booked.

61 regressions added (541 in all, all pass). All checks pass. Gate: 1,500 calls, 0 plain and 0 perfect-ear failures outside hold-in-middle.

## Still open

- A second voice's plain yes (spouse, teen, neighbour, TV) with no speaker-change signal from the voice layer.
- Spanish speech: Whistle is English-only, so a Spanish-speaking child still books.
- A stop that also keeps the visit ("keep Tuesday, but no more calls") drops the visit; the line now says so, but the caller's wish is not met.
- A screener's "stay on the line" is still cut off by the pickup timeout.
- A second answering machine during a caller's hold is still read as voicemail.
- A lone "No way!" during the notice is still read as a refusal.
- Garbled cut-offs ("Yeah, but wh—" heard as a yes) and an impossible callback date (February 30th) are not caught.
