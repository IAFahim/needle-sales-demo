# Tooling

## StateSmith and ess

- **StateSmith 0.22.2** turns a PlantUML state diagram into code. Here the code is C#, in the namespace `Machines`.
- **ess** ("easy StateSmith", Fahim's own tool, repo `IAFahim/ess`) runs StateSmith 0.22.2 with the right arguments and turns the generated C# class into a **partial struct** with a nested `Vars` struct, so it runs in Unity ECS and Burst jobs. Every `.cs` in `needle-sales-demo` is made by `ess r`.

### Make the code again after changing a diagram

```
cd scenarios/<Scenario>
ess r
```

This writes `<Name>Sm.cs`, `<Name>Sm.md` and `<Name>Sm.sim.html` beside the `.puml`. Strip comments by hand from the generated Opening and Qualify `.cs` and `.sim.html` files because `ess r` re-adds them. Then run every check:

```
cd checks
dotnet run
```

Every line must start `ok`. The run takes about 3 seconds once built.

### Build ess from source

ess has no release, so build it:

1. Install a .NET 10 SDK. In the cloud sandbox the dot.net installer host was blocked by the proxy; Ubuntu's `dotnet-sdk-10.0` from apt worked (SDK 10.0.115, runtime 10.0.15).
2. Clone `IAFahim/ess`, then `dotnet publish src/Ess` and use the published `ess` binary.

### Diagram settings

Each `.puml` ends with a `$CONFIG` block in TOML:

```
/'! $CONFIG : toml
[RenderConfig]
AutoExpandedVars = """ ...the variables, one per line, as C# fields... """
[RenderConfig.CSharp]
NameSpace = "Machines"
[SmRunnerSettings]
transpilerId = "CSharp"
[SmRunnerSettings.smDesignDescriber]
enabled = true
...
'/
```

Variables go in `AutoExpandedVars`, so a guard can say `[callBack]` and an action `callBack = true;`. In C# they live in `m.vars`.

### Running StateSmith without ess

The judges in the Closing rounds also ran StateSmith's own CLI, `StateSmith.Cli` 0.22.2, to regenerate a candidate fix. Two quirks:

- It only ran with `DOTNET_ROLL_FORWARD=Major` set, because it targets an older .NET.
- It only writes output under a terminal, so in a script run it as `script -qec "ss.cli run --here -b --no-ask" /dev/null`.

Its output is a class, not a struct. Three small edits turn it into exactly what ess makes. Prefer ess.

## StateSmith rules that bite

These caused real bugs. Read them before editing a diagram.

1. **Events bubble** from a state to its parent, then the grandparent, until something handles them. Unhandled events are ignored.
2. **A trigger with no action consumes the event.** `FinalGoodbye : QUESTION` swallows `QUESTION` there; nothing above sees it. Use this to stop an event bubbling.
3. **An internal behaviour with a guard** (`State : EVT [g] / a;`) consumes the event only when the guard is true. Otherwise it bubbles.
4. **An internal behaviour and a transition on the same event in the same state both run.** StateSmith lists internal behaviours before transitions, and the internal one doesn't stop the transition. Example: a counter `X : QUESTION [n < max] / n += 1;` plus `X --> Y : QUESTION` in the same state will count and leave. Put the fallback transition on the parent instead, or make the counter a self-transition. `tools/clash.py <file.puml>` lists every state where this happens; it should print `[]`.
5. **Declare a composite state before anything refers to it**, or StateSmith fails with error #460 ("cannot be re-declared").
6. **A transition from a parent to its own child is local**: the parent is not exited and re-entered.
7. **A self-transition exits and re-enters**, so `enter /` runs again. That is how a counter in `enter` counts attempts.
8. **Guarded transitions are tried in order**; the first true guard wins. `<<choice>>` points are evaluated at once, top to bottom, and need an `else`.
9. **`Start()` does not reset variables.** Set them before `Start()`, which is how a hand-off passes flags in.
10. **No includes, no reusable submachines.** PlantUML `!include` fails to parse in 0.22.2. Entry and exit points exist but don't give reuse. draw.io pages merge into one machine, and ess reads only `.puml`, `.pu` and `.plantuml`. So one stage is one file.

## Pictures

The `.png` beside each diagram is a screenshot of the mermaid diagram inside the `.sim.html`, taken with headless Chromium.

- `tools/package.json` lists what the renderers need: `@sparticuz/chromium`, `puppeteer-core` and `mermaid` 10.
- `tools/render4.mjs <sim.html> <png>`: one image, scaled down to at most 8000 px wide. Chromium repeats tiles past 8192 px, which looked like a duplicated diagram.
- `tools/render5.mjs <sim.html> <png>`: cuts a very wide diagram into strips about 7000 px wide, stacked. Used for Closing, whose natural width is about 19,000 px.

The renderers expect `node_modules/mermaid/dist` beside them.

## The simulator site (GitHub Pages)

- Built from the `gh-pages` branch of `needle-sales-demo`: `index.html` (one link per scenario), `.nojekyll`, and each `scenarios/<Name>/<Name>Sm.sim.html` at the same path as on `main`.
- To publish a change: copy the new `.sim.html` to the same path on `gh-pages`, add a link in `index.html` if it's new, commit and push. GitHub's "pages build and deployment" run then publishes it.
- Find the address in the repo's Settings, Pages, "Visit site". Anyone with the link can open it. The repo is public too.

## The models (needle-cs)

The offline pipeline runs two models through `needle-cs`, the engine repo:

| Model | Job | File in needle-cs |
|---|---|---|
| Needle 3 | text to one typed event | `ref/hf/needle3.cact`, `ref/hf/config.json`, `ref/hf/tokenizer/tokenizer.model` |
| Whistle | speech to text | `ref/hf/whistle/whistle.cact` |

`needle-cs/tools/ref.lock` pins each file by SHA-256 and size. Never use other weights.

Two ways to get them:

1. `tools/fetch.sh` in needle-cs downloads from Hugging Face and checks each file. Hugging Face can be blocked.
2. The needle-cs pre-release `models-2026-12-07` mirrors the same four files, unchanged. Its release notes give the install commands. Both models are Apache-2.0 per their model cards; the release carries the licence files and model cards.

Either way, check the four files before you use them. In the needle-cs folder:

```
awk '$1=="file" && $4!="cactus" && $5!~/whl$/ {print $2"  ref/"$6}' tools/ref.lock | sha256sum -c
```

All four lines must end `OK`. On 2026-12-07 all four printed OK here.

## The gate script

`qa/gates.sh <needle-cs> <out dir>` builds and runs every gate. See [07-checks.md](07-checks.md).

## Limits of the cloud sandbox this was built in

Useful if you work in the same kind of environment:

- Outbound HTTPS goes through a proxy. `github.io`, Hugging Face and similar model hosts were unreachable. That is why the models are mirrored on a needle-cs release. Links GitHub generates for files pasted into a release body (`user-attachments`) were refused; attaching the files as release assets worked.
- GitHub access was scoped to Fahim's repos. `gh` worked only through `gh api` REST calls; GraphQL calls (`gh pr`, `gh repo view`) failed. The Pages build status API was refused, but the Actions runs list showed the Pages build result.
- New GitHub repos couldn't be created from the sandbox; Fahim created them.
