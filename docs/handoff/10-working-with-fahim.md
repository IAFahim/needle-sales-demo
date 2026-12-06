# Working with Fahim

How Fahim has asked for the work to be done, from his own messages. Follow these unless he says otherwise.

## Pace and autonomy

- **Don't ask before routine steps.** His words: "Why do you wait for me? ... I'm not your babysitter ... use your common sense." Inside the repo work (editing diagrams, regenerating, running checks, pushing to a work branch, installing build tools from the system package manager) just do it and report the result.
- **He still decides the big, outward or hard-to-undo steps:** merging to `main`, publishing to the Pages site, running a downloaded program (like building `whisper.cpp`), anything sent outside the project. Ask once, in one line, with the facts he needs.
- **"Rigorously" means break rounds.** When he asks for a stage "complete" or "rigorously", that means five breaker and judge rounds with checks, not just a first draft.
- **Look before saying it isn't there.** When he says something is ready ("it should be ready, look"), go and check the real thing.

## Git and GitHub

- Work on a `claude/...` branch. Push to `main` only after he says so ("Merge and publish" for Closing).
- No pull requests unless he asks for one.
- Commits end with a `Co-Authored-By:` line for the AI that made them.
- He creates new repos himself.
- Keep the generated `.cs`, `.md`, `.sim.html` and a `.png` beside each diagram, in clear folders, one folder per stage.
- A new stage gets its `.sim.html` on `gh-pages` and a link in its `index.html`, once he says to publish.

## Privacy

- Real call recordings, the call script and anything taken from them (timings with names, transcripts) stay out of the repos and the Pages site. Callees are never named in the repos.

## Style of results

- Plain, short answers that lead with the result. Tables over long prose.
- Every machine gets a plain README: what it does, how to read the picture, every state, event and variable, click-throughs he can try in the simulator.
- Say what was not done and why, and what is assumed (for example, which waits were measured and which were guesses).

## Research

- The final plan was frozen by him on Nov 25: no changes to it unless he asks.
- His design choice stands: Needle only labels, StateSmith machines do everything else, and a big model never speaks in a call.
