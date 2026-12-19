# Wave 3: unit 6 (Work and authority)

> **History (2026-12-19).** The old design of Work and authority, replaced when Work was rebuilt. Current truth: [note 49](49-layer-5.md#work) and [note 39](39-configuration.md).

Historical design. [Layer 5, slice 6](49-layer-5.md#work) replaced this program with Work's board.

Purpose: keep what root asked and what it became, decide by one policy whether an act needs a yes and whose, ask
every question with five outcomes and a named next party, and ask root only what the policy makes theirs. Ceiling:
2,645 / 1,868 lines (`tools/units.json`), raised by the measured 3 / 58 of the second M2 run's flow (a vacancy a casting change
walks again, the builder's mode in Settings) and a measured 2 / 2 of an agent's answer that told no tier, said in words, and before by the measured 140 / 58 over the 2,500 / 1,750 the M1 pass set when Work held
877 lines and only the holder runner stood open. Since then it holds the holder runner, the supervisor's questions,
the panel, the bus's requests and timers, Settings' rows for the policy (the policy itself is Access's), and the asking of the one ruler for commands (its rules' words and
starting rules, root’s card's always, Settings' list, its lines unfolded where they ran past 200 characters), which replaced the command
kinds Lines classed. Tests at most 0.7 of
production. Builders read this note and `06-work-harvest.md`.

## What stays from the settled rules (the harvest has the sources)
- **One gate for every yes** (the unit `Daoris.Access`, `18-policy.md`, `21-gate.md`). The policy is one list of rules in IAM's shape, held by Access's `Gate`; this unit asks it
  and puts what it says to a role or root. A Daoris act of its own (its verb, from the actor and channel it comes through, never from anyone's words; never a command) is the kernel's `Act`
  `land` or `ask.part` at a place (machine, group, repository), made in a role (the builder's); the rules that match decide,
  the strictest effect winning: `allow` (passes), `ask(resolver)` (a role answers, never from a session that made the work, or root) or `deny` (refused, nobody asked); no rule
  matching is root’s, as is an act the closed list does not name and an unreadable policy. A rule names a role or `*` for any act. A rule's paths (globs from the repository; a
  landing carries the paths its change touches, a renamed file under both names) apply it only when one of them matches; a glob that overruns its time applies only a rule
  stricter than allow. Paths are for a landing's rules alone. A home starts with rules, written out with the policy's first write and root's to change
  or delete like any: `* * machine allow` (the act `*` is every act with no pattern), `ask.part` the `supervisor`'s to ask, and `land` at the machine with the paths `daoris.json` and
  `daoris.lock` root’s (root adds the gate scripts and the brief to its globs where they want them guarded). Settings shows each act's effect at the machine
  with the rule that decides it, and for a landing the files of its rule as a line a glob; a press writes at once. The console's `policy set <act> <place>
  allow|deny|root|ask:<role> [paths…]` (an act is `land`, `ask.part`, `*` or `run:<pattern>`) and `policy remove <act> <place> [paths…]` write the same rules. The landing's card says root is asked because the
  change touches files the settings name only where the deciding rule has paths. The policy lives in the home, never in a repository: a branch cannot loosen it. A deny never refuses a press of root.
- **The policy changes only by root's own act**: a window press or a press at the host's seat, each a direct write whose channel Access
  checks (root’s actor; an agent's or anonymous channel changes nothing), with no proposal and no accept: root’s "always" on their card, their *Save*, effect
  menu and held *Remove* in Settings, a pick on an act's row, the seat's `policy` line. Root is never evaluated. An agent's word, a relayed quote or a file saying
  "approved" never changes it.
- **Root holds no role.** A role is a kind of answering (reader, supervisor); its holder is an agent
  configuration. A role nobody holds is vacant and passes the question up its line (repository, then group, then
  machine supervisor). A question nobody could answer waits as vacant (no agent holds it yet: Home and the strip show it as root’s to mind, whom it
  waits for and until when, with nothing to answer before its exit; a holder cast meanwhile takes it, walked to past each holder that failed it (another agent cast in its place takes it), seen by a watch on `casting.json`, which root edits by hand; a touch of the file, or an error of the watch, is one
  read on a bus timer two seconds later, read again a few times while it cannot be read) for `vacancyHours` (the casting's, a day unless
  it says), counted from when it became vacant and kept in the question's facts and as a timer on the bus, so a restart keeps the count; each
  change of the casting counts it again with the hours it says then (a casting that cannot be read counts nothing again), so a vacancy of 0 sends it to root at once. Only then it reaches root once, as the final exit: one notice with the
  whole story (what, who held it and how long, why each could not, the one answer needed), told once, kept by the home.
- **Root’s words reach work by one door, with no model in it** (`28-words.md`). Said at a registered repository (the console's `open <repository> <words>`, the window's composer with its repository picked), they are
  kept as a `said` and open one session there at once: its title the first line cut at 80 columns (`Ledger.TitleOf`), its brief the words verbatim, its line started through `WorkOptions.Start`; no question is asked and
  no agent runs before the builder's. Said with no repository picked, the composer puts them to the Daoris assistant. `Work.PartAsync(ask, by)` is the one path that opens a session at a repository, for root’s say and
  for a builder's `ask_part` alike: the cycle refusal, then for a caller that is not root the gate's decision of `ask.part` at the repository's place (root passes undecided), then `opened`, the `part` request where a
  session asked it, and the start. A part asked again is the one found by its asker, repository and title under the said it was asked in; the same words said twice are two sessions.
- **An agent's word never exits a session as landed.** A session exits as landed only on a `line@tip` code proved landed (Delivery's witness, checked by Lines against Copies) or, where its
  work changed nothing, by root’s own *Finish* (an exit with neither a landed reference nor a reason), and with a reason otherwise. A session is open from its `opened` fact until its `exited` one (no take: `27-session.md`); a builder's part (`ask_part`) is opened with its one `part` request (`23-part.md`), ended by the session's exit; nothing
  leaves an exit; a title names nothing, the id does.
- **A question to root carries** what it is in the asker's words, what yes does, what no does, where to look, how it
  is known, who asked on which model; construction refuses one without them. Those words are its holder's prompt's: root’s card says the act's kind
  and what yes and no do in the catalogue's words, over the evidence it decides on (`13-window.md`, follow-ups). One wait is one row, counted once.

## The contract

```csharp
public sealed record SaidId(string Value);                               // what root said: the ledger's `said` fact
public sealed record SessionId(string Value);                             // Kernel's: `s-<8 hex>`, minted here when a session is opened; the one id of the piece of work
public sealed record QuestionId(string Value);
// `Rule`, `Decision` and `Effect` are Access's (`18-policy.md`); `IWork.Access` is the one decision point this unit asks.

public sealed record Question(string Asker, string Model, string? Role, bool ToRoot, string What, string IfYes,
    string IfNo, string WhereToLook, string HowKnown, DateTimeOffset Deadline, string Subject);   // all required when ToRoot
public sealed record Answered(QuestionId Id, Outcome Outcome, string Words, string By, string Tier);

public interface IWork
{
    Task<SaidId> SayAsync(string words, Actor by, CancellationToken ct);       // the words, verbatim: `said`
    Task<Parted> PartAsync(PartAsk ask, Actor by, CancellationToken ct);       // the one open path: cycle, decision for a caller that is not root, `opened`, the part's request, the start
    Task ExitAsync(SessionId session, string? landed, string? reason, CancellationToken ct);   // `exited`: landed `line@tip`, a reason, or neither
    Gate Access { get; }                                                         // the gate: decide, explain, and root's writes
    Task<Asked> AskAsync(Question question, Actor asker, CancellationToken ct);   // to a role's holder, or root; the question's id and its `review` request's
    Task AnswerAsync(QuestionId id, Outcome outcome, string words, Actor by, CancellationToken ct, string? tier = null);
    Task<QuestionAnswer> HeardAsync(Asked asked, CancellationToken ct);        // the reply of its request; TimedOut at its deadline
    Task<bool> WithdrawAsync(Asked asked, Actor asker, CancellationToken ct);  // the asker needs it no more: its requests end, refused
    IRowSource Rows { get; }                                                     // kinds `ask`, `question`, `holder`
}
```

`Outcome` is Delivery's five (pass, red, refused, timed out, broken). The `Actor` (Kernel, D5) is the one the channel an
answer came through was opened to (root’s seat, a holder's or a builder's session), never named in the words. A question is asked as
its asker's own minted actor (a job carrying the session for Delivery, the part for Lines), recorded on the
question; Work never stands in for an asker, and checks no asker against its actors: every caller is in-process code that passes the actor it minted. One predicate decides independence: an
answer by an actor of the session of the question's asker, or of a maker of the work judged, is refused as `own-work`; a holder is minted for
its inquiry as its own session and must be the one bound to the question.

## Inside

- Said, opened and exited facts (one `ledger.jsonl`) and questions are fact logs (the kernel's); every state is a fold. A write to the ledger is read, judged and appended under the
  ledger's lock. Question facts are enveloped for the bus (`15-bus.md`): a holder's turn is a request to it for the casting's
  `turnMinutes` (30 unless it says, never past the question's deadline), and one the bus ends `TimedOut` makes the question root’s; the question's deadline is the term of its asker's request, and its vacancy is a timer. A question is `asked`, then `opened` once the bus holds what it opened
  for it, citing the asked fact; one asked with no `opened` (a kill came between) was never asked. Every question opens one bus request of kind `review`
  with it (its term the question's deadline); the asker waits on that request and reads its reply (outcome, words, who, tier), and the
  reason and the holders' requests from the question. Asking again with the same asker, role, place and subject returns the same question,
  and the same request, while it waits; once answered it is a new question, and an asker that restarted reads the answer again from the
  request it kept (Delivery's and Lines' facts name it), so no receipt is written. Withdrawn before it is answered (what it asked about has
  changed, or the asker is gone: `question.taken`, by ending its request), the question's requests end, nobody may answer it, and a wait on it
  reads a refusal.
- The policy is one file in the home (`policy.json`, `{ revision, rules }`; a file of no such shape, the old `statements` among them, is unreadable, so every call goes to root until it is mended by hand), read by the gate and held in memory while the file's time and length are
  as it read them and it wrote nothing since, so an ask reads no file and a change, a hand's among them, is read at once; the log (`rules.jsonl`) keeps the rule facts (`rule.made`, `rule.changed`, `rule.removed`, each
  naming who wrote it and the old and the new rule) and whether the policy could be read (`policy.unreadable`, `policy.restored`); the decisions are one `decided` fact each but a plain allow of a `run`, in `decided.jsonl`, a log of their own (a landing's once for its run, candidate and rule, at the act's start, where Delivery first acts on it).
- **One ruler for commands** (D11). A harness's permission ask (to run a command or a tool) is ruled by the same rules, as Claude Code's own `permissions` and
  Codex's rules are, on argv: Lines reads the ask (`Patterns`, lowering by the kernel's `Shell`) into the act's argv, Access keeps the rules, matches the act and decides. A shell tool's text (Claude's `Bash` and
  `PowerShell`; Codex's `exec_command`, which codex-acp 2.12.1 sends as
  `rawInput {command, cwd}` with the command a string, read in the machine's shell, PowerShell on Windows) lowers to its simple
  commands, each an argv, only when it is all Codex's literal subset, which a small recogniser per shell reads with no parser:
  plain words, single-quoted strings (PowerShell's `''` a quote) and double-quoted ones holding no `$`, backquote or `\`,
  joined by `&&`, `||`, `;` and `|`. Anything else cannot be lowered and matches nothing, so root answers: braces, globs,
  `\` in bash, `~`, `^`, `#`, `$`, a backquote, a substitution, a redirect, a background `&`, a control character or a carriage
  return, anything beyond ASCII (Unicode spaces, typographic quotes and dashes), a bash word opening with `=`, and in
  PowerShell a bare `$ @ , %`, a `-Param:value`, an empty word, or a word still holding `"` or `""` within double quotes
  (Windows PowerShell 5.1 drops the one and splits the others for a native program). A shell tool's own argv (`command` as an
  array) is read only as exactly a shell named bare and its script (`bash|sh|zsh -c` or `-lc`, `powershell|pwsh [-NoProfile] -Command|-c`);
  any other array is opaque. A known file tool (`Read`, `Edit`, `Write`, `MultiEdit`, `NotebookEdit`, `Grep`, `Glob`) is the
  tool and the places it names (`Glob`'s pattern among them where it is whole or holds `..`); any other tool, its name and all
  its arguments; a tool with no name is opaque (the door never names one by its title, a label anyone may write; the ask shows the title as its own `title:` line, for display only). An ask is
  placed from the directory `exec_command` says (Codex's `cwd`; no other tool's arguments say one): one outside the copy leaves it unmatchable, even by a rule naming it; one
  that says none (Claude's, whose shell keeps a `cd` across calls, while Daoris sees only the commands Claude asks about) has
  only its whole paths placed, so a relative place from it reaches root unless a rule names the command as written; the copy's root counts as a place inside it. A harness
  rule's pattern is a pattern of argv tokens (the program by its name, `.exe` dropped and any case, unless it is given as a path, which only a
  rule naming that path matches; a last `*` any remaining tokens, then `!<glob>` tokens none of them may match; `{repo}/<glob>`
  a place inside the line's copy), with a principal (the asking role, or `*` for any role), a place (the repository, the group or the machine, and below) and an
  effect: `allow`, `review` by a role (that role's holder reviews it, as any question to a role, root at its exit) or `root`. A
  `{repo}` token takes only a literal path: never a provider's (`env:`, `HKLM:`), a stream's `:` past the drive, a device, long
  or network path, a home's `~`, a variable, a wildcard the program expands (`* ? [ ]`), a `..` (taken after any link on the
  way), nor one with a part ending in a dot or a space; its full path, links and junctions followed (where they nest past
  eight, no place), must lie in the copy's root (any case on Windows), off its `.git`, `.claude`, `.codex` and `.mcp.json`.
  Each simple command takes the strictest effect of the rules that match it (root, a role, allow), as Claude Code's ask
  beats its allow; a pattern that overruns its time matches only a rule stricter than allow; every part of a compound must be matched, and the strictest part decides the whole; a part no rule matches,
  or an ask that could not be lowered, is root’s. A Daoris act and a harness `run` never cross: a rule of the act `run` meets only a command, any other only an act. By default everything a harness asks goes to root: `full` never
  asks, and `ask` and `own` reach the ruler whenever their harness asks. The ruler is a line of defence in its own right, built
  to hold alone where the vendors leave the last wall to a sandbox: it fails closed on anything it cannot lower or classify; a
  sandbox, where an agent runs one, is a further layer, and neither excuses the other. Pushing rules into each agent's own
  matcher (Claude's `allowedTools`, Codex's `.rules`) to spare asks is a later step. The builder's starting rules are of the same list,
  editable as any: the file tools on `{repo}/**`, a search only where it names its place there, its served tools, and no shell. A starting allow is an
  allow nobody chose, so ask mode starts from the files of the copy and grows by root’s answers; the policy's first write
  writes them out. Root’s card for an ask a rule may name offers *Once*, *From now on…* (one list: this session, 1 hour, 1 day, *Always* in its repository, *Always* everywhere, and *A role decides these…*, a link to Settings' rules), *No* and *Never…* (a menu: a deny rule for every role in its repository or everywhere, and the ask answered no; strictest wins in the gate), for the asking role in its
  repository or everywhere; a card for `grant` or `configure` offers once and no alone; the patterns are the card's field, a line a
  part (five at most; more are refused with the reason, never cut short), prefilled with the narrow suggestion Claude Code's
  "don't ask again" makes (a tool of subcommands' words to its subcommand, and the script a `run` names, then `*`; any other
  command exactly as asked), which root may widen; a part that runs another command or moves the shell's directory (`cd`,
  `Set-Location`, `pushd`, `popd`), or holds a word no pattern can say, offers none. A card is answered by a caller holding `answer` (root holds it; D13).
  An always is a yes, and only once the answer stands are its rules written, one a line (`rule.made`); an allow
  broader than any suggestion (a bare `*`, or one straight after a command) is said on the card (`work.answer.broad`), never
  refused. A harness rule's uses are counted in memory and written by the first use a minute or more past the policy's last write (any
  write carries them), which alone refreshes Settings: a use never rewrites the file each time and never waits (where the
  policy's lock is held elsewhere, the count waits for the next write), and a restart loses at most that minute's uses; a Daoris act's evaluation counts none,
  being polled while rows are built. Settings lists the rules in one list, each labelled with its action, effect and place (made, by, last used and uses
  under it), with *Save* (the pattern as edited, a harness rule's), a menu (*Change the effect…*) setting each other effect (allowed, root,
  a role cast at its place) and a held *Remove* (`rule.removed`), a caller holding `configure` and `grant` (root holds them); a change is made of the policy's own
  copy of the rule (`rule.changed`), so its uses are counted once. Holders answer YES or NO only; the tidy that merges and
  drops rules comes with the assistant. Settings' *Roles* offers each builder casting row's harness mode (`mode/<place>/builder`: own, full, ask), the pick
  drops rules comes with the assistant. Settings' *Roles* offers each builder casting row's harness mode (`mode/<place>/builder`: own, full, ask), the pick
  (a caller holding `configure`) written to that row, `own` never written, and a change applying from the builder's next part; a holder of any other role answers read-only, so it has none.
- A question to a role goes to its holder: Delivery's reader requirement and the panel both ask through here; the
  holder is resolved from the workspace's casting (a small declared table: role → agent kind and account rule), vacant
  when none (a holder that failed leaves it vacant, nobody above is asked in its place), then the final exit.
- Root answers through `AnswerAsync` as root’s actor; for M1 that is a press typed at the seat, the console that runs the Host
  (the shell's window comes in wave 4).
- Rows: `ask` (what was said, since when, its sessions as the lines they run as (`line/<id>`) and the figures `done` and `total` of them; the console reads it, and no list draws it), `question` (Waiting
  on its role's holder; NeedsYou while vacant, its deadline the vacancy's end and no act, and when root’s, with its deadline and the acts `yes` / `no`), its title the question's own words and its answer's detail the outcome, who answered (an actor worded by `Describe`, never its id) and the holder's words, with the prompt Daoris put to a holder (bound with it, cut at 2,000 characters and written to the question log once for a holder; the holder's reply that merely repeats it is not quoted) as a child row of kind `prompt` and shape `Well` (its title the words "what the holder was told", its detail the prompt) that the card folds under a press, only a child of that shape, and `holder` (an `Agent` row about the line a role question stands at, Working while the question stands: the role, the agent and account it is cast to,
  the tier it runs at; it goes with the answer). Words in
  `src/Daoris.Work/Words.json`.

## Behaviours to prove

1. Words keep root’s words; opening makes an open session, restarted by the next start if it has no line; the ledger checks that a landed reference is a `line@tip` no other exit holds, and Lines exits as landed only on a landed proof (never an agent's word):
   a proof that does not say landed never exits it.
2. The decision, which is Access's (`Daoris.Access.Tests`): the starting rules, the strictest matching rule winning, an unreadable policy and an act the list does not name giving `root`, a write refused unless it came from root’s actor.
3. A question to a role reaches its holder; a vacant role passes up; nobody → one final-exit notice, never repeated after
   a restart.
4. An root question missing a field is refused at construction; one answered from its asker's session is refused.
5. Each of the five outcomes reaches the asker through its request's reply (`HeardAsync`); one given while nobody waited is read again from the
   request the asker kept, and asked again once answered is a new question.

## Slices

1. Asks, quests, the policy asked, rows: behaviours 1 and 2.
2. Questions, casting, vacancy, the final exit, answering by actor: behaviours 3, 4, 5.
3. Later (wave 5): the shared host that exchanges quests, records and disclosed knowledge between machines; it serves no
   window and answers no machine path.
