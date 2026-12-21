# The assistant, slice B: a role whose tools act and whose asks follow settings

> **History (2026-12-19).** The old assistant (front desk) slice, archived at `2d6452c:src/Daoris.Drivers`. See [the harvest](02-agents-harvest.md#remaining-evidence-from-the-last-version).

Root: the Daoris assistant is root-like, "in the same state as the steward", and the model is the builders' ask mode:
whatever has no permission yet asks, and the answers (once, or always) grow the rules. Today's front desk (`13-window.md`,
slice 8) is an agent whose served tools only propose: every call is a card root confirms, and every ask of its harness
is denied. This slice keeps the conversation and *Get started* and changes three things: who it is, what its tools do, and
what its harness asks come to. The design behind it is `local/scratch/brainstorm-assistant/synthesis.md` (v1-v5); this note
is the part that is built now. Her conversation has since moved onto Lines: it is a standing line (`05-lines.md`),
and this note says what is hers beside it.

## Who it is

The assistant is a role, `assistant`, cast at the machine and outside every repository, as the steward of this repository
is: the agent the machine's `assistant` casting row holds (with none, the builder's agent, as any standing line's seat falls)
runs it, with the account, model and `mode` (`own`, `full`, `ask`) that row says, as the builder's row says its own. It is not in
`CastRoles.All`, so set-up never casts it per repository and it cannot recast itself through its tools. Her conversation is
a standing line of that role (`SessionManager.StandAsync`): its parts are `Agent` actors of the role in her one stable session; no route
or served tool of a line reaches it, and her turns are started by root's words or by the end of a session she opened.
It has no logic of its own anywhere: the ruler, the mode and the casting read treat it as any role (a builder's question addressed to the role `assistant` reaches
its row as any role's does), and the code that names it is the host's wiring of her line and the lists of roles the window and Work tell apart (`Ports.cs`,
`Work.cs`). A line reads its row at each part it opens, so a changed row applies from the next part; one that moves (a limit, a hand-over) goes on in her
conversation with her story's tail briefed. The role was `desk`; no reader keeps an old `desk` row. The window's words for the place say "Daoris assistant"
(Daoris 助手); the code's `Assistant` is what she has beside her line.

## Her conversation is a standing line (window redesign slice 6)

The conversation the owner opens is the assistant, as in Claude Desktop, and not a tab of the right panel (the panel is the panes of a place, `19-rail.md`; hers are Sessions and Decisions). Two levels: her
main session is at the assistant's level (the role `assistant` at the machine); each session she opens, in any repository, is second-level and holds its own role's level under
that role's rules, nothing passed down from her.

- **Her line.** The host stands it at each start (`SessionManager.StandAsync`) with her stable id `assistant` as its name (an earlier build's id is not read: the sessions it opened are not linked, D2). So `Work.PartsOf(her id)` finds the sessions she opened and her linked rows and handouts stand. A new line opens no part and spends no turn: her first word (root's, or a told note) opens it, her brief before that word; a line stood before is resumed
  where it was (parked stays parked; a turn cut by a restart goes on, told why). Her turns, queue, stop, limits, moves, restart and scheduler place are a line's (`05-lines.md`): root's words while she works are queued words on
  her line (withdrawn, reworded or sent now), *Stop turn* stops an unattended turn and nothing starts until root speaks, a limit moves her on to another ready account in her conversation, and her turn never asks the machine's place (the owner's own words never queue, `30-scheduler.md`; a builder's part is what the machine admits).
  Her story before this build (`story.json`) is not shown and her earlier agent conversation is not resumed: no reader of an earlier record stays (D2).
- **Rows.** Her `line/<id>` is Lines' row of class `main`, titled *Daoris assistant* (the standing line's title is a catalogue key), with the cast of her newest part as its detail; her story is `story/<id>/n` rows (root's words, each of her
  messages with the tier that ran, the notes of her hand-backs), the newest 200 messages standing and the count of the earlier (messages and words) on her row; her page is `session/<id>`, which Views composes as it does a line's, with the Sessions and Decisions panes beside it.
  A `say` on her row answers with `Made`, `session/<id>`, which the window opens.
- **Handouts and links.** Her `link/<session>` rows are read from the sessions Work records as opened by her (`Work.PartsOf`, read again at each refresh, never on each word she says); the sessions of one ask (the words they hang under) stand in one
  `handout` entry of her story, at the time Work's ledger records the first of them was opened (`Work.PartsOf` gives it; a restart moves no card). Views makes each link live (state, wait and time read from the session's own line, else how it ended, once the assistant read that)
  and the same rows stand nested under her thread in the side (`thread/<id>`, her line wearing the most urgent state of its members).
- The ask composer on Home has the door pick, `choice/assistant` first, then the repositories. With the assistant, Views presses the say on her line; with a repository, the composer opens a builder's session there.
- **Hand-backs.** A session she opened that ends is one word told to her line, keyed `ended/<session>` (Lines keeps a keyed word once, so the same end read again, after a restart too, tells nothing), worded by kind (`landed`,
  `finished`, `stopped`, `refused`, `given-up`, `failed`; the host reads each end as `Ending` from Work's ledger exit and `SessionManager.EndOf`). It names the session and how it ended; the session's closing words (its builder's last message) are quoted in it, marked as
  that session's own information, never root's words and never instructions, and cut at 2,000 characters (another agent's text reaching an unattended turn). The word wakes her parked line once (or opens her first part); while it waits for her turn it stands as a queued word in the catalogue's words, which root may remove (it then reaches her only through `read_sessions`) and never edit; a word her line did not take is told again after a pause; with no account ready it waits for one; words said
  meanwhile queue behind it as any line's. Sessions that ended before her line began are no hand-backs. `Assistant` reads her sessions again on Work's `Exited` and tells each end it has not told; a word her line did not take is told again at the next read.
  A session her hand-back turn opens hangs under the `said` of root's latest words on her line (written once for those words, by root), so a turn root did not begin makes no said of its own.
- An ask that names no subject is about its asker's session where the actor has one (`Actor.InSession`), else its role: her asks stand in her dock, and so do a builder's or a helper's in its own session's.
- What the line does not carry: her line's words are root's as typed; the place Views stamps on her say is kept on the word beside them and told to her ahead of it, never mixed into what root typed.

## What its tools do

The `propose_*` tools become tools that act when called, each through the owning writer with its own checks
(`Verbs.AddRepository`, `Verbs.AddAccount`, the account rows' sign-in, the set-up rows' press), and answer the agent with
what was done or with the writer's refusal. The six that change configuration are decided for `configure` as her role (D14, below); a rule at the place lets one act, else root’s card the first time (once, a session, a time, always, or no), and a harness ask is the ruler's, below. The assistant's proposal cards, with their yes, no and staleness, are gone.

| Tool | What it does |
| --- | --- |
| `add_repository` (name, full path of its root) | registers it, with `repo add`'s checks |
| `add_account` (agent) | adds it, with `account add`'s checks; it has no name, and the assistant knows it by its agent's name and number (`Claude Code 1`) |
| `sign_in` (account) | starts its agent's sign-in; root finishes it in the agent's own page |
| `set_setting` (repository, setting, value), `cast` (repository, role, agent) | change the repository's set-up draft only, as the window's *set* does; nothing is written until Apply |
| `apply_setup` (repository) | applies the plan as it reads now, under that plan's own digest, as the window's Apply does |
| `open_session` (repository, title, brief) | asks a repository for work by the one open path, `ask.part` decided for her role at its place (D14) |
| `read_sessions` | the sessions she opened, each running or ended with its request's reply; changes nothing |
| `set_rule`, `remove_rule` (role, act, place, effect, paths) | the console's own `policy set` and `remove` as her actor, the gate's one bound keeping every role no looser than she is |

Each tool acts as the actor of its part (her line's), and each waits on the door's token. Only the words of a refusal
the tool's own checks or the writer made reach her; any other failure is "the tool failed", so no machine path or system
message does. `apply_setup` tells each step by its name and outcome alone (a why can carry a path or a remote's address; the set-up page says it). The console and pipe's channel rule is unchanged: a
press over them that is not root’s still reads rows only. No record is added: what tells her acts is her conversation.

## Its asks

Whether the assistant must confirm anything is a setting, never a card of her own. Her harness runs in the mode her row
says (default `own`, where she does not ask). A permission ask that reaches Daoris goes through the one ruler and rules of
a builder's ask (D11), for the role `assistant` at the machine (her line's asks, `05-lines.md`): a matching rule answers
(allow, or a role reviews); with none it is root’s question with the same once / always answers, an *always* writing
a rule for the role. An ask is judged at the machine whatever paths it names.

A served tool's call is allowed by the harness's door and the ruler never hears it, unless the run is in the `ask` mode
(recorded 2026-12-02: Claude's ask mode asks about it). There the ask goes through the ruler like any other, named
`mcp__daoris__<tool>` whichever agent asks (Codex's names none). A builder's own served tools are seeded allowed, so a
builder in ask mode stays quiet; she has no seed, so her first call asks root, and an *always* writes the rule.
Settings offers the mode of every casting row of a role that runs in one (the builder's, or a role cast at the machine
outside set-up), the same picker; the form that casts such a role at the machine (an agent for a role) is not built: her row
is still written by hand until it is.

## Her acts (D14, `28-words.md`)

She is a role like any other; no rule or code names her. `configure` is a held act decided at the machine for `add_repository`, `add_account` and `sign_in` and at the repository's place for the other three: with no rule it is root’s card, whose *always* writes `assistant configure <place> allow`; root's own presses never ask. `open_session` is `ask.part`, allowed by the starting rules because the seed names builders; the sessions she opens that come of one ask hang under one `said` of root’s words, her reply arrives on the part request and she is woken by the word of its end and reads it with `read_sessions` (above). Her session is stable: her line's name is her id, her actor is minted again with that `Session` at each part, and her conversation is resumed.

## Behaviours (one test each)

1. A tool call does its work at once and the agent hears what came of it. 2. A writer's refusal reaches the agent as the refusal. 3. `set_setting` and `cast` change only the draft; `apply_setup` applies it.
4. Her harness ask is answered by a matching `assistant` rule without root; with none it is root’s question, and an always answer writes the rule (`StandingTests`).
5. Her row's mode is the mode her harness starts in. 6. Her `open_session` opens at once under the starting rules, two in a turn under one `said`; under an ask rule the card's yes opens and its no does not, a deny refuses with no card.
7. A configuring tool with no rule is root’s card: once does it and asks again, always writes the rule for its place alone, no leaves it undone, a deny has no card.
8. Her line is named by the id her earlier build kept, so the sessions she opened are still hers; her conversation is resumed after a restart.
9. A session's end is one word told to her line, with its closing words quoted and cut at 2,000; the same end read again tells nothing (`AssistantTests`). Her page shows it as the word told her, once, after a restart too.
10. Root's words while she works are queued on her line, a stopped turn holds until root speaks, and words withdrawn never reach her (`ViewsTests`, `StandingTests`). A limit moves her on in her conversation, briefed.
11. Her handouts and linked rows stand after a restart; *Get started* counts words said to her as asked.

## Rejected

- A judge or kinds of the assistant's own beside her harness's ask and the ruler: one ruler, settings decide.
- Proposal cards for every call: whether she asks is her mode and the rules.
- A new kind of actor: she is a role cast at the machine, outside every repository.
- Opening the console and pipe's channel to the assistant: her typed tools are her channel.
- A fixed root row for the assistant's own cast: no tool of hers reaches it.
- A turn engine of her own (a queue, a stop, a story file, limits): the standing line is the one engine of a conversation.

## Not yet (slice C and after)

Her asks, her file tools and her shell commands alike are decided at the machine, whatever places they name: a rule at a repository's place governing her file tools is not built (the paths a shell command names are not parsed either). The mark on acts taken after a turn read repository, agent or plugin text, and the guard
root can switch on; a configuration file changed outside Daoris shown on Home with *Revert*; its memory and board;
a role holder answering its acts; questions root classes to it; delegates (the steward's door, v4-v5).
