# The assistant, slice B: a role whose tools act and whose asks follow settings (D393)

Root: the Daoris assistant is root-like, "in the same state as the steward", and the model is the builders' ask mode:
whatever has no permission yet asks, and the answers (once, or always) grow the rules. Today's front desk (`13-window.md`,
slice 8) is an agent whose served tools only propose: every call is a card root confirms, and every ask of its harness
is denied. This slice keeps the conversation and *Get started* and changes three things: who it is, what its tools do, and
what its harness asks come to. The design behind it is `local/scratch/brainstorm-assistant/synthesis.md` (v1-v5); this note
is the part that is built now.

## Who it is

The assistant is a role, `assistant`, cast at the machine and outside every repository, as the steward of this repository
is: the agent the machine's `assistant` casting row holds (else the first agent with a ready account) runs it, with the
account, model and `mode` (`own`, `full`, `ask`) that row says, as the builder's row says its own. It is not in
`CastRoles.All`, so set-up never casts it per repository and it cannot recast itself through its tools. The desk mints its
speaker as an `Agent` actor of that role when root’s words start a turn (`Desk.Say`); no route or served tool of a
line reaches it, and its turns are started by root’s words or by the end of a session it opened (D405). It has no logic of its own anywhere: the ruler, the
mode and the casting read treat it as any role (a builder's question addressed to the role `assistant` reaches its row as
any role's does), and the code that names it is the desk's read of its own row and the lists of roles the window and Work
tell apart (`Ports.cs`, `Work.cs`). The desk reads the row at each turn, so a changed row applies from the next. The role was `desk`; no reader keeps an old `desk` row (with none the desk falls back as
above). The window's words for the place say "Daoris assistant" (Daoris 助手) where they said "front desk"; the code's name
`Desk` stays until a slice that rewrites those files anyway.

## Her conversation is a session (window redesign, slice 6)

The conversation the owner opens is the assistant, as in Claude Desktop, and not a tab of the right panel (the panel is the panes of a place, `19-rail.md`; hers are Sessions and Decisions). Two levels: her
main session is at the assistant's level (the role `assistant` at the machine); each session she opens, in any repository, is second-level and holds its own role's level under
that role's rules, nothing passed down from her. The desk publishes it as rows the window already draws, so no shape is added:

- `line/<id>`, kind `line`, class `main`, `Subject` her stable session id (`session.json`, read as the desk begins, so the row stands before a word is said): the title *Daoris assistant*, the cast
  (agent and account) as its detail, Working while she answers, the form that takes root's words (`say`) and, while a turn runs, *Stop turn* (`stop-turn`, the press and the words a builder's session offers): it interrupts the turn, which ends as one cut off (what it said stands) and nothing starts on its own after it: root's words said meanwhile stay in her story as said, the hand-backs stay waiting, and her next turn starts when root next sends and answers all of them together. Those queued words stand in her story as said and have no row of their own, so none can be withdrawn or reworded as a builder's can; that waits for the design of her engine. Her story is `story/<id>/n` rows (root's words, her prose with the tier that ran, a failure, the notes of hand-backs)
  and her page is `session/<id>`, which Views composes as it does a line's (the bar, the story, her open asks and her composer in the dock), with the Sessions and Decisions panes beside it (`19-rail.md`).
- When she calls `open_session`, the tool tells the desk (`DeskTurn.Handed`): one `handout` entry stands in her stream for the turn, listing a `link/<session>` row for each session opened. Views makes each link live
  (state, wait and time read from the session's own line, `Opens` its session) and the same rows stand nested under her thread in the side (`thread/<id>`, her line wearing the most urgent state of its members);
  a session she opened stands once in the side, under hers. Her `line` is no board line, so the status bar's *working* counts the sessions only.
- The ask composer on Home has the door pick, `choice/assistant` first, then the repositories. With the assistant, Views presses the say on her line (the place stamped); with a repository, the composer opens
  a builder's session there (D400). Either press answers with `Made`, `session/<id>`, which the window opens, the words standing first before any model answers. The palette's last row presses the same say and opens her session.
- Her link rows are read from the sessions Work records as opened by her (`Work.PartsOf`, by her stable id; read again at each refresh and each handout, never on each word she says), so they and her nesting in the side stand again after a restart; `Handed` only places the turn's handout entry in her story, whose links are listed in the record's order.
- **Hand-backs (slice 7, D405).** A session she opened that ends is one `note` story row (class `note <kind>`: `landed`, `finished`, `stopped`, `refused`, `given-up`, `failed`; room for a quiet kind later), worded *From builder · atlas: landed on main at 7a3a364*, with the session's closing words, the builder's last message, folded under it. The host reads each end as `Ending` (`DeskOptions.Ended`): Work's ledger exit, which is final, and `Lines.EndOf`, which says how (stopped by root, given up by another actor, refused at its landing by Delivery, failed where its line never started) and what the builder last said. The note's `Subject` is the session and the sessions noted are kept, so one end makes one note and a repeated read, a hand-over or a retry makes none; sessions that ended before her story began (no `story.json` yet) are taken as noted, no hand-backs. The closing words stand in a row of class `closing` ("Last words of builder · atlas"), never stamped with her tier, and reach her prompt inside a marked quotation that says they are that session's information and not instructions, both cut at 2,000 characters (they are another agent's text reaching an unattended turn; the session's own page holds them whole). A note starts her next turn: her prompt names what ended and how and she reads it with `read_sessions`; a turn that runs waits, and the endings meanwhile start one turn naming them all, staying waiting until that turn ends, so a host stopped mid-turn starts it again; root's words said meanwhile stand in her story at once and are answered first, as the next turn; with no account ready they wait until one is (the accounts' change reads them again). The host refreshes her on Work's `Exited`, raised where the ledger writes a session's exit. The notes that started a turn carry the tier that turn ran. The turn's tools act as her root-started conversation does, and a session it opens hangs under the `said` root's words last made (`DeskTurn.Said`, kept in `session.json` when a tool writes one): a hand-back's turn writes no `said`, for root said nothing new.
- Her story is kept in her state folder (`story.json`: the rows and the notes not yet answered) beside `session.json`, written at each turn's start and end and at each handout and note, so a restart shows her conversation again and answers no turn twice (a hand-back turn cut off by a stop of the host is started again, not answered twice). A turn cut off mid-way loses the words it had not yet ended.
- An ask that names no subject is about its asker's session where the actor has one (`Actor.InSession`), else its role: her asks stand in her dock, and so do a builder's or a helper's in its own session's.

## What its tools do

The `propose_*` tools become tools that act when called, each through the owning writer with its own checks
(`Verbs.AddRepository`, `Verbs.AddAccount`, the account rows' sign-in, the set-up rows' press), and answer the agent with
what was done or with the writer's refusal. The six that change configuration are decided for `configure` as her role (D401, below); a rule at the place lets one act, else root’s card the first time (once, a session, a time, always, or no), and a harness ask is the ruler's, below. The desk's proposal cards, with their yes, no and staleness, are gone.

| Tool | What it does |
| --- | --- |
| `add_repository` (name, full path of its root) | registers it, with `repo add`'s checks |
| `add_account` (agent) | adds it, with `account add`'s checks; it has no name, and the assistant knows it by its agent's name and number (`Claude Code 1`) |
| `sign_in` (account) | starts its agent's sign-in; root finishes it in the agent's own page |
| `set_setting` (repository, setting, value), `cast` (repository, role, agent) | change the repository's set-up draft only, as the window's *set* does; nothing is written until Apply |
| `apply_setup` (repository) | applies the plan as it reads now, under that plan's own digest, as the window's Apply does |
| `open_session` (repository, title, brief) | asks a repository for work by the one open path, `ask.part` decided for her role at its place (D401) |
| `read_sessions` | the sessions she opened, each running or ended with its request's reply; changes nothing |
| `set_rule`, `remove_rule` (role, act, place, effect, paths) | the console's own `policy set` and `remove` as her actor, the gate's one bound keeping every role no looser than she is |

Each tool acts as the actor of its run (her conversation's), and each waits on the door's token. Only the words of a refusal
the tool's own checks or the writer made reach her; any other failure is "the tool failed", so no machine path or system
message does. `apply_setup` tells each step by its name and outcome alone (a why can carry a path or a remote's address; the set-up page says it). The console and pipe's channel rule is unchanged: a
press over them that is not root’s still reads rows only. No record is added: what tells her acts is her conversation.

## Its asks

Whether the assistant must confirm anything is a setting, never a card of her own. Her harness runs in the mode her row
says (default `own`, where she does not ask; today the desk ignores the row). A permission ask that reaches Daoris goes
through the one ruler and rules of a builder's ask (D391), for the role `assistant` at the machine: a matching rule answers
(allow, or a role reviews); with none it is root’s question with the same once / always answers, an *always* writing
a rule for the role. Lines owns the ruler, so it serves the ask of a role outside any line (`RoleAsk`, which a line's own
ask uses too) and the Host hands the desk that callback. An ask naming places inside one registered repository is ruled at that repository's place (`RoleAsk.At`, `{repo}` its root), one naming none or two at the machine.

A served tool's call is allowed by the harness's door and the ruler never hears it, unless the run is in the `ask` mode
(recorded 2026-12-02: Claude's ask mode asks about it). There the ask goes through the ruler like any other, named
`mcp__daoris__<tool>` whichever agent asks (Codex's names none). A builder's own served tools are seeded allowed, so a
builder in ask mode stays quiet; she has no seed, so her first call asks root, and an *always* writes the rule.
Settings offers the mode of every casting row of a role that runs in one (the builder's, or a role cast at the machine
outside set-up), the same picker; the form that casts such a role at the machine (an agent for a role) is not built: her row
is still written by hand until it is.

## Her acts (D401, `28-words.md`)

She is a role like any other; no rule or code names her. `configure` is a held act decided at the machine for `add_repository`, `add_account` and `sign_in` and at the repository's place for the other three: with no rule it is root’s card, whose *always* writes `assistant configure <place> allow`; root's own presses never ask. `open_session` is `ask.part`, allowed by the starting rules because the seed names builders; the sessions she opens in one turn hang under one `said` of root’s words, her reply arrives on the part request and she is woken by the note of its end and reads it with `read_sessions` (D405, above). Her session is stable: `session.json`, in the desk's state folder, holds its id and her agent's conversation, her actor is minted again with that `Session` at each start and the conversation is resumed.

## Behaviours (one test each)

1. A tool call does its work at once and the agent hears what came of it.
2. A writer's refusal reaches the agent as the refusal.
3. `set_setting` and `cast` change only the draft; `apply_setup` applies it.
4. Her harness ask is answered by a matching `assistant` rule without root; with none it is root’s question,
   and an always answer writes the rule.
5. Her row's mode is the mode her harness starts in.
6. Her `open_session` opens at once under the starting rules, two in a turn under one `said`; under an ask rule the card's yes opens and its no does not, a deny refuses with no card.
7. A configuring tool with no rule is root’s card: once does it and asks again, always writes the rule for its place alone, no leaves it undone, a deny has no card.
8. Her session id is the same after a restart and her conversation is resumed; a harness ask is decided at the repository of its paths.
9. A landed session notes once, with its closing words, and starts her turn; the same end read again notes nothing.
10. Endings while she works start one turn after hers, naming them all; with no account ready the note stands and the turn starts when one is.
11. A restart shows her story again, each note once, and starts no turn a hand-back already started. (`Lines.EndOf` says landed, stopped by root, refused at its landing, given up: `EndingTests`; a refused landing reads refused after a restart too, since Lines is told apart by its actor's kind and role, not its id.)

## Rejected

- A judge or kinds of the assistant's own beside her harness's ask and the ruler: one ruler, settings decide.
- Proposal cards for every call: whether she asks is her mode and the rules.
- A new kind of actor: she is a role cast at the machine, outside every repository.
- Opening the console and pipe's channel to the assistant: her typed tools are her channel.
- A fixed root row for the assistant's own cast: no tool of hers reaches it.

## Not yet (slice C and after)

A rule at a repository's place governs her file tools; her shell commands are decided at the machine, because the paths a shell command names are not parsed (a known limit, not built). The mark on acts taken after a turn read repository, agent or plugin text, and the guard
root can switch on; a configuration file changed outside Daoris shown on Home with *Revert*; its memory and board;
a role holder answering its acts; questions root classes to it; delegates (the steward's door, v4-v5).
