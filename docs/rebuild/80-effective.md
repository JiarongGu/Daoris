# 80. What a role asks for and what runs

DRAFT. Working notes for the build. To be rewritten once the code is final.

## Design settled

- `ActClass` moves to the shared vocabulary with `RuntimeProtocol.Own(class)`. Configuration computes the role's own rules (class to refused,
  ask, allow) with the gate's own judgement and keeps them with the attempt's `Given`. A missing class is refused.
- `RunStart` carries the rules in place of `Harness`. A restricted role is every class refused.
- The card says how a launch holds each class: `Loose` (asks no one, only allow can be kept), `Omits` (a launch can leave it out), `Waits`
  (every act waits), `Absent` (never given). `ReadOnly` names the classes a read-only launch still gives. `Catches`, `Restrictable`,
  `ReportsFullTier`, `TurnRan.FullTier` go.
- Per act truth: decided only where the provider waits for this act, or a door. `Catch` is decided, seen, stopped. A report says the program
  itself turned an act away before it began.
- Breach: an act that went ahead in a class the run's rules do not allow is recorded, the run closes and the session says so.
- One judgement whether a cast can carry a session. It serves starts, moves, readers, hand-over offers and the preview of every cast.
- A refused opening (the program will not run this cast as asked) is not retried. A move whose new cast never opened goes back, a limit move
  goes on to the next candidate.
- Evidence: asked (cast), expected (Ready, the program's own applied setting), ran (turn). An effort belongs to the model it was reported for.
- Claude: `permissions.ask` names every known own tool; stop allowing own classes itself; `--tools` with known names when a class is not
  allowed; `get_settings` before Ready.
- Codex: approvals wait; `accept` or `decline`; refused classes left out by features; `agents.enabled=false`; child threads; `model/list`.
- Grok: `--permission-mode default`; client hook `x.ai/hooks` PreToolUse with a long timeout holds every class; profile without background
  tools; cancel turns Grok starts itself; read-only and restricted by `tools`.

## Choices and what they rejected

- Refuse a cast that cannot keep a rule, not run it and disclose.
- Truth per act, not a promise per class.
- Always hold on Claude and Grok, not only where a rule needs it.
- Grok's client hook, not its permission questions (its own settings can silence them).
- No `--dangerously-bypass-hook-trust` for Codex, so `run: ask` passes Codex over.
- Refuse an unsupported effort, not substitute.
- Go back after a failed opening, not fail.
