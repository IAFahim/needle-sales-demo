# Qualify

The questions after the opening, from the salesperson prompt's qualifying section: solar first, then one of three paths. Needle labels each answer as yes, no, a number (money questions only), unclear or a greeting, read against the question just asked; this machine picks the next question.

Made by `ess r` (StateSmith 0.22.2): `QualifySm.cs`, `QualifySm.md` and the simulator `QualifySm.sim.html`. No picture yet.

## The questions

| # | State | The line, in short | Answers |
|---|---|---|---|
| 4 | `AskingSolar` | "Do you have solar on the house?" | no: path 1, to the bill. Yes: to ownership |
| 5 | `AskingBill` | "Is your electric bill around $150 a month or more?" | yes or $150+: band 3. $100 to $149: band 2. Under $100: `BillTooLow`. No, unclear or a greeting: question 6 |
| 6 | `AskingBillOver100` | "Is it over $100?" | yes or $100+: band 2. No or under $100: `BillTooLow`. Still unclear: "about $150" is recorded (`billAbout150`, band 1) and the call carries on |
| 7 | `AskingRoofType` | "Is the roof shingle or tile?" | recorded either way |
| 8 | `AskingRoofCondition` | "Is the roof in good shape?" | recorded either way |
| 9 | `AskingShade` | "Is the roof shaded?" | recorded either way |
| 10 | `AskingBillsCurrent` | "Are you up to date on your PG&E bills?" | yes: on to credit. No: `BillsBehind`, a polite close with no call back, as for credit under 650 |
| 11 | `AskingCredit` | "Is your credit above 650?" | yes: `Qualified`. No: `CreditTooLow` |
| 12 | `AskingOwnership` | "Do you own the panels?" | yes: path 2, to True-Up. No, "I don't own them" or "they're leased": path 3, to battery (read with `AnswerSlot.PanelOwnership`, so it is not taken for a renter) |
| 13 | `AskingTrueUp` | "Do you get a True-Up bill?" | yes: question 14. No: path 3 |
| 14 | `AskingTrueUpAmount` | "Is it $1,800 or more?" | yes or $1,800+: `Qualified`. Lower or no: path 3. Unclear: `Qualified`, amount unknown |
| 15 | `AskingBattery` | "Would a battery interest you?" | yes: question 16. No: `NothingToOffer` |
| 16 | `AskingEv` | "Do you have an electric car?" | recorded either way |
| 17 | `AskingPanelsEnough` | "Do the panels cover your use?" | `Qualified` either way |

"Not yet" to question 4 is a no answer, not a decline: Needle's answer pass has a `no` label that is an answer, and a `decline` pick has to be backed by refusal words ("not interested", "no thanks").

Each question works as in [Opening](../Opening/README.md), including the not-suitable events the salesperson sends when the caller volunteers them: the answer wait, one re-ask for a greeting, an unclear turn or a number on a yes-or-no question, two repeats, one re-ask after silence, a short answer to "what is this about?" before the same question again, a polite close that keeps the call back for "call me later", and the same global exits. `Qualified` hands the call to the middle (still a stub) and the other endings go to Closing, as listed in `checks/CallLinks.cs`.

## Numbers

Questions 5, 6 and 14 let one amount through the privacy guard (`AnswerSlot.Dollars`). Code reads it, never Needle: "$150", "1,800 dollars", "one fifty", "a hundred and fifty". Needle sees the turn with the digits taken out. A turn with more than one number, more than five digits, an `@`, or words like account, phone, card, zip, address or street is still held back as before. Times of day (`AnswerSlot.TimeOfDay`) are read the same way for the booking stage, which is not built yet.
