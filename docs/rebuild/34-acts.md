# Acts: the act is data, matching is Access's (design 46, slice 1)

> **History (2026-12-19).** The old act-as-data and command matcher slice, whose code is not in the solution. Current truth: [note 36](36-microkernel.md) and [note 41](41-runtime.md).

Purpose: what a session asks the gate to judge was a `Call` whose command parts were predicates captured over the asker's
copy. A decision made of closures cannot be recorded, shared with the dispatcher that will route acts, or tested by a
table. Slice 1 makes the act data; it changes no decision. It lands in three branches: 1a the act and its matcher (built),
1b each driver's vocabulary table, 1c Cedar's check of a rule's pattern when it is written.

## 1a: what was built

- **`Act`** (`src/Core/Daoris.Kernel/Acts/Act.cs`): an immutable record: `Kind` (`run`, `land`, `ask.part`, a held act), `Role`,
  `Actor`, `Place`, `Session`, for a `run` its `Command` (`ActCommand`: the parts, each a raw argv, the `Cwd` the ask says
  or none, the work area's `Root`), for a `land` its `Paths`. A `run` that cannot be lowered carries no command and
  matches no rule: root answers (unmatched). Fields no decision reads (act id, cause, door, deadline, effect class, the tool it came
  from) come with the slice that reads them.
- **`Shell`** (`Acts/Shell.cs`): the pure lowering of a shell's text or a shell tool's own argv to argv, in the literal
  subset of the shell's recogniser; moved whole from Sessions, so every driver lowers by one grammar.
- **`IWorkArea`** (`Acts/Act.cs`): the kernel's port for what a word names inside the work area; its memo for one walk,
  `Resolution`, is Access's (`Matcher.cs`), its only user. The act keeps each argv raw, with its `Cwd` and `Root` as they
  were resolved (links followed) when asked, as before; what a word of an argv names is resolved afresh: each walk of the
  rules makes a fresh `Resolution`, so a link changed between the ask, the drawing of the card and its press is seen (a
  directory changed after the ask is left to the recheck before release that design 46's slice 2 adds). Within one walk
  every rule reads the same memo; each walk reads the disk afresh, so a `Decide` that is not an allow, which walks a second
  time for when an earlier allow ended (`EndedOf`), reads it twice. Sessions fills the port (`CopyArea`, over
  `Patterns.Inside`, the classifier Daoris's own tools use), and the host must wire it: `WorkOptions.Area` and the gate's
  area are required, since a composition without one would send every `{repo}` rule (the builder's seeded file tools among
  them) to root without a word.
- **`Matcher`** (`src/Daoris.Access/Matcher.cs`): the pattern grammar and its matching over the argv and the resolution, and
  `Suggest` (a card's narrow pattern), beside `Globs`. Kept as they were and pinned by tests: a bare `*` matches no argv yet
  carries the delegation; `!` tokens are collected from anywhere in the pattern and checked only against the surplus tokens
  of a last `*`; a glob that overruns its 100 ms bound throws, and the gate takes it as a match only for a rule that asks
  root or denies; the case-sensitive `Grep` and `Glob` exception that lets the copy's root be their place.
- **`Gate.Decide(Act)`** (`Decide(Actor, Act)`, `With`, `Explain`) replaces the `Call` forms; `Call` and its closures are gone.
  `Decided`, the policy file, rule keys and their hashes are unchanged. `ActAsk` carries an `ActCommand` where it carried
  closures, and its `Kind` as the act names it; Work makes the `Act` from it, its actor and its place.
- **One name, one thing.** A landing's kind is `Act.Land` alone (`IReviews.Land` was the same constant); Map's enum of an
  edge's correction is `CorrectionAct` (its stored property `Correction.Act` and its values keep their names).
- **Where the judging stays.** Work's target-repository place and the card's deadline, the gate's live session and time
  expiry, Reviews' audit-once recheck; the act lives in memory only, and a stored question keeps its fields.

## Tests

Each case has one home: the lowering in `ShellTests`, the act's own copy in Kernel's `ActTests`, the matcher in
`MatcherTests`, the product's classifier and the ways past the ruler in `PatternsTests`, the gate in `PolicyTests` (and
`ActDecisionTests` for a pattern that overruns and the work area read afresh). The gate, session and Work tests build acts
from concrete argv, so a matcher regression turns them red (the old helpers returned fixed answers and ran no matcher).

## Left to 1b and 1c

1b: a driver decodes its provider's frames into a typed call, so no provider tool name is read outside its driver
(`Patterns.Read`'s tables, the card headline in `WorkRows`); Codex's `exec_command` if nothing produces it. Pin wire-to-decision
parity per provider first (Codex emits `Bash` on Windows, joins legacy argv and gives no edit paths; Gemini answers by mode
before Work; ACP carries arbitrary tool names). 1c: a pattern is parsed by the matcher's grammar when it is written (policy
set, Settings, a card's always, validated before the answer is taken); the read path keeps today's validity.
