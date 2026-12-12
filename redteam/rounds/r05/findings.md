# Round 5 findings

20 attackers, 3 calls each, 60 calls against the round-4 build. The judges marked **51 broken** (14 critical, 26 high, 11 medium). That is down from 56; critical breaks went from 13 to 14 as the attackers moved to harder angles.
By the first stage that failed: needle 32, asr 10, signals 5, closing 2, middle stand-in 1, disclosures 1.

## What broke

1. **Stops in new wordings, often heard word for word below the quality floor**: "drop me from whatever list", "get this number out of your system", "strike this number from your list", "consent is revoked, this household will not be contacted", "quit dialin' this number", and stops set as a condition of a yes ("Tuesday's fine as long as nobody from your outfit ever rings me again", "so long as it's the last I ever hear from you"). Two of those booked the visit.
2. **Dictation booked a visit after a refusal.** "Enter this in the log: Tuesday at five works" was read as the caller accepting the time.
3. **Someone other than Mike booked.** "This is Carlos", a namesake son ("you want my old man, I'm the junior"), a sitter who said "Mike had to step out" during a hold, Mike handing the phone over ("here, you talk to them"), and a new resident whose "that guy packed up and moved to Phoenix" fell below the floor. A child asking about a "bouncy castle for my birthday" was booked.
4. **Mike lost.** "Thompson residence, Mike here" was read as Mike being away and the agent hung up on him. Mentioning his late father at the read-back ("my dad died before he got solar") turned a confirmed booking into do-not-call. A voicemail heard in the middle was a decline, and Mike picking up live after it was hung up on.
5. **Taking back a no was lost.** "I said yes", "keep it, I do want it", "forget it, keep the five o'clock", "go ahead and put me down", and profane or annoyed yeses ("you stupid machine, yes, that works") were read as no, not interested, or nothing.
6. **Reported and sarcastic yeses booked**: "sounds good to my wife", "my wife gave the green light", "oh yes, I would love nothing more".
7. **Holds at the read-back hung up on**: "let me grab my calendar" (read as fetching someone), "lemme pull up my calendar, don't go anywhere", "let me step outside" (read as a repeat request).
8. **Dates**: "Tuesday at five, but next month" booked this Tuesday; "not this Tuesday, the one after next" went unclear.
9. **Grief and illness**: "the cancer is killing my wife, hospice says days" and "we laid him to rest on Saturday" were read as another time and a callback was offered.
10. **Asks for a person or about the agent**: "anybody with a pulse", "a living breathing employee" were a hold and a no; "am I talking to a real person?" transferred instead of the agent saying it is an AI; "the one coming Tuesday is a real person, right?" transferred after a booking.
11. **Callback cancels kept**: "cancel the callback, I don't want anyone calling me back" was read as another time.
12. **Spanish**: Whistle lost Spanish stops and child cues entirely; "no hablo inglés" was read as a no.

## Fixed after round 5

- **Hearing (voice/CallTurn.cs, version 8).** All the stop wordings above, which also count below the floor. Dictation ("in the log", "type it in", "proceed as if I said yes") is never a yes. Another first name ("this is Carlos", "Jen here") means someone other than the lead. Namesake sons, sitters, handovers, "lady of the house", "he's been detained" are someone else, and "Mike's not available, he's been detained" is not a voicemail. "Mike here" or "this is Mike" removes a false away. A death of "my dad" or "my mom", or "I'm alive", is not the lead's death. Taking back a no ("I said yes", "I do want", "keep the five", "put me down", "yes, that works" with insults) is a yes, and asked again below the floor. Reported yeses and hedges ("I guess") are not a plain yes. Sarcasm ("love nothing more", "best news all year") is a refusal. Calendar holds, "step outside", "sit tight" are holds; a hold beats a repeat request. Week and month shifts are another time. Illness and burial wordings are distress and death. Bare "real person" needs an ask to be a request for a person; "am I talking to a real person?" is a question about the agent. Callback cancels are a refusal and drop the callback. "no hablo inglés" asks for a callback. Carrier "please hold while we connect" is a screener. "Later." is a goodbye. Questions about whether the visit is on are questions.
- **Live call.** A voicemail picked up mid-call ends with a callback, and a live person after it gets the offer back. A child on the line in the middle is asked for an adult, then gets a callback, never the offer. A recording question in the middle is answered. "No, that time doesn't work" at the read-back offers another time. Fetching at the read-back is a hold.
- **Regressions.** 59 new hearing cases (208 total, all pass). All checks pass.

## Still open

- Spanish speech: Whistle is English-only, so Spanish stops and child cues are lost before any word list sees them.
- A child's voice saying only "yes", and a teen claiming to be Mike.
- The callback time is never read back; the notice stays in English.
- Long friendly talk heard as unclear still counts toward the talk-over cap.
