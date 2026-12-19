Read at 6868b96.

# Lifetimes: how long a permission lasts (kernel route, after slice 7)

> **History (2026-12-19).** The old design of how long a permission lasts (D15), which was never built into the solution. Current truth: [note 36](36-microkernel.md) and [note 39](39-configuration.md).

Nothing built or run when this was written. Purpose: root's card answers a permission ask once, for this session, for a
time, or always, and that is the whole of it. A lifetime is two attributes of a rule (`Until`, `Session`), read at the
act by the one filter the gate already walks behind. Nothing outside the gate asks how long anything lasts, and no
timer runs. The same landing closes the gap `28-words.md` handed on: a card never offers an answer that a stricter
matching rule would leave without effect. Built on `local/scratch/design-sessions/abac-survey.md`, ideas 1 to 7.

## Where the survey is wrong against the code

- **"`Walk`, `Held` and `Clear` read only rules alive" needs no change in any of the three.** Each already works on a
  rule list it is handed (`Gate.cs:85`, `:111`, `:162`). The filter goes where the list is made, three places.
- **"Lines tells the gate a session ended."** Work owns the gate (`Work.cs:36`) and writes the exit (`Work.cs:218`).
  Lines tells nobody anything new.
- **"Her session grants survive a restart, which is right."** Her session never ends at all (`Agents/Assistant.cs:153`
  keeps the id for good), so for her "this session" would be an always under another name. It is not offered (section 1).
- **Idea 6's "the earliest `Until` among the allows that give it the act"** is the wrong end: any one of them gives the
  act, so the hold ends with the latest. Section 3 needs neither word.
- **"The card says the earlier grant ended (read from `rule.expired`)."** Until the next write there is no such fact,
  only the dead rule in the file. The gate reads that (section 4).
- **A call does not carry its session today.** `Call` has an actor string (`Model.cs:12`), and the builder's is spelled
  `session:<id>` (`Lines/Asking.cs:46`), a second spelling of the session inside the actor field.

## 1. The four lifetimes

`Rule` gains `Until` (an instant; none: no end) and `Session` (an `s-…` id; none: every session). `Call` gains
`Session`, the caller's `Actor.Session`. One private filter in the gate:

`Alive(rules, session, now)`: the rules whose `Until` is absent or later than `now`, and whose `Session` is absent or
equal to `session`.

| Lifetime | What is written | Ends |
|---|---|---|
| Once | nothing: the yes clears this call, as today | with the call |
| This session | an allow with `Session` = the asking session, at the ask's own place | when Work writes that session's `exited` |
| A time | an allow with `Until` = the press + the duration, at the ask's own place | at `Until`, read off the clock at each act |
| Always | today's rule, at the scope the menu names | when someone removes it |

**Where each reader gets its list.** `Held`, `Clear`, `Unrestricted` and the body of `Walk` do not change; each reads
the list it is given.

- `Walk` (`Gate.cs:162`): `Alive(RulesOf(file), call.Session, clock.Now)`. Every decision, `Explain` included.
- `Holds` (`Gate.cs:82`): the same, with `by.Session`, then `Held`.
- The bound (`WhyNot` `:117`, `ChangeAsync` `:253`): `Alive(all, null, clock.Now)`, so `Clear` and `Unrestricted` see
  no session rule at all (section 3).
- `Standing` (`:203`): the rules not dead by time, every session's. A dead rule is never decided on and never shown.

`Key` (`:210`) gains `Session` and not `Until`: a session rule is a rule of its own beside an always of the same
pattern; a second time grant of the same key replaces the first.

**Which session.** The asking session is the asker's `Actor.Session`, and "this session" is offered only where Work's
ledger holds that session open (`opened`, not `exited`): a rule keyed to something that never ends is an always.

- *A builder's session*: its `SessionId`. Every part, hand-over and job of the session shares it (`27-session.md`), so
  the grant survives a hand-over and a restart, and reaches no other session of the same role.
- *The assistant's stable session*: no ledger row and no exit, so no "this session". Her card offers once, a time,
  always. This is the rule above, not a case for her: a holder's or job's actor, whose session is its own id, gets the
  same three.
- *A role holder answering*: the rule is keyed by the asker's session, never the answerer's. A holder answers yes or
  no in words and has no menu (`WorkRows.cs:173`), so its yes is once.

**Ending.** A session rule matches only calls of its session, and an exited session makes none (`SessionManager` refuses to
start one), so the attribute is authoritative and removal is housekeeping. Work gives the gate `open(session)`, a reader
of its ledger's open sessions, and one test, `Gate.Gone` (the time has come, or the session is not open), ends a rule
everywhere: `Alive` leaves it out of every decision, `Standing` out of Settings, and the write path's one sweep
(`ChangeAsync` first drops every rule that is gone, each with a `rule.expired` fact that carries the rule and no `By`)
removes it from the file at the next rule write. An exit takes no policy lock and a start sweeps nothing. The uses write
(`Used`) sweeps nothing.

## 2. Offer only what can take effect

`Gate.With(call, candidates)`: the same walk over the alive rules with the candidate rules added (a candidate replaces
a rule of its key), written nowhere. It is exact for the call at hand and analyses no pattern.

One caller: `Work.ActAsync`, where the act is at hand (the act, its command as argv; it was the call's predicates). When the decision is an
ask and the ask has suggestions, it asks `With` for the suggested allows at the call's place. Decided allow: the
suggestion stands as today. Decided anything else: the suggestion carries the deciding rule (`Suggestion.Beneath`),
and the card offers *Yes, once* and *No* and names that rule in Settings' own words (`RuleWords`). A rule-writing verb
pressed on such a card is refused (`WorkWords.RefusedVerb`).

A held act needs no check: its card appears only where no rule of the act matched (`Held`, `Gate.cs:88`), so its allow
always decides. `land` and `ask.part` cards offer no rule (`28-words.md`, section 3). All three scopes of *Always* cover
the call's place and a stricter rule matches whatever the candidate's place is, so one check answers for every scope.

## 3. Lifetimes in the bound

- **Allows only.** `Valid` (`Gate.cs:221`) refuses `Until` or `Session` on an ask or a deny (`Refusal.Row`). A
  restriction that lapses is a loosening nobody pressed, and nobody would be there to bound it.
- **`Tightens`** (`:105-108`): between two allows of one key, the made rule tightens only where it ends no later than
  the old (an absent `Until` is the latest). A later or removed `Until` is a loosening. Today the pair is "same rank,
  same resolver: no change", which would let a holder of `grant` turn a one-hour allow into an always.
- **No further than the writer's own hold.** In `Unbound` (`:96-103`), the check of the act itself
  (`Unrestricted(rule.Act)`) reads only the rules that end no sooner than the rule being written (a removal of an ask
  or a deny counts as endless). A writer whose `configure` ends at 15:40 hands on at most until 15:40, and no always.
  The check of `grant` reads every alive rule: what a writer wrote stands after its `grant` goes (D13).
- **A session hold hands nothing on.** The bound reads `Alive(all, null, now)`. Session rules are allows only, so
  leaving them out only removes holds: sound. No writer of rules has a session that ends today (the assistant's does
  not, a builder has no rule tool); when one does, the rule to add is "the written rule carries the same session".
- **A time hold is handed on within its end**, by the third point, for held and pattern acts alike.
- Root is unrestricted by its attribute and meets none of this. An answer that writes is still held to `WhyNot` before
  it stands (`Work.cs:355-356`), so a non-root answerer's session or time answer for a pattern act is `Wider`, as its
  always is.

## 4. The card and the Settings row

The fixed list, in this order (`Policy.Lifetimes`, one array; no free entry). The clock starts at the press.

| Verb | English | 中文 | Offered |
|---|---|---|---|
| `yes` | Yes, once | 仅此一次同意 | always |
| `session` | Yes, for this session | 本会话内同意 | the asking session is open in the ledger |
| `for-60` | Yes, for 1 hour | 同意 1 小时 | the card has a suggestion not beneath a stricter rule |
| `for-1440` | Yes, for 1 day | 同意 1 天 | the same |
| `always-<scope>` | Always, in {repository} / Always, everywhere | 始终，在 {repository} / 始终，所有仓库 | the same |
| `no` | No | 不同意 | always |

Session and time answers write an allow at the ask's own place (`Policy.Scopes(place)[0]`), for the patterns in the
card's field, as an always does. The scope stays the always's alone: a narrow grant has no
reason to be wide, and a lifetime sits on allows only.

- **Beneath a stricter rule**: "Only once can be offered: a stricter rule also covers this and still decides. {rule}"
  / “只能同意一次：还有一条更严的规则管着这件事，仍由它决定。{rule}”. Root changes that rule in Settings, Permissions.
- **Asked again after a grant ended**: the decision carries `Ended` where it is not an allow and would be one with the
  file's dead rules counted (the latest of their ends). The card's detail then begins "An earlier permission for this
  ended {until}." / “此前为此给过的权限已于 {until} 到期。”, the time typed and drawn in the reader's own time
  (as `WorkRows.cs:135`). After the next rule write the dead rule is gone and the card says nothing; `rules.jsonl`
  keeps the `rule.expired`. A session grant needs no such sentence: its session asks nothing again.
- **The Settings row** (`SettingRows.cs:131-146`): the detail gains "ends {until}" / “{until} 到期”, or "ends with the
  session “{title}”" / “随会话“{title}”结束” (the title from Work's ledger). A rule with a lifetime offers the held
  *Remove* and no effect menu: an ask or deny cannot carry a lifetime. Remove is today's press (`:282`), which names
  the rule by its key, the session included. The row leaves the list at its end with no press.
- **The console** (`Host/Verbs.cs:159-176`) writes and removes rules with no lifetime, as today. The card is the one
  way to write a lifetime; Settings removes any rule.

## 5. Stored data

No reader, converter or guard for an earlier shape (compatible-builds).

| Store | Change |
|---|---|
| `policy.json` | a rule gains `until` and `session`, both absent on an always |
| `rules.jsonl` | a new fact, `rule.expired` (the rule, no `by`); `rule.made` shows the lifetime in its rule |
| `decided.jsonl` | a `decided` fact gains `session` (the caller's) and `until` (the deciding rule's); its `actor` is the builder's actor id, no longer `session:<id>`; the rule's key includes its session |
| Work's question log | `asked` may carry `ended` and a suggestion's `beneath`; an answer's verb says which lifetime was pressed |

**What an old home loses:** nothing. An always written by this build has neither key, so a policy written before it is
already in the current shape and its rules read as always. No version stamp is added. A question open across the
upgrade keeps its old answers.

## 6. The deletes

This slice adds; it deletes little, and says so.

- `Lines/Asking.cs:46`: the `$"session:{line}"` actor string. `RoleAsk.Lower` takes the asker (`RoleAsk.cs:43`), and the
  call carries its id and session. Nothing reads the ledger's `actor` (searched).
- `Gate.cs:108`: "same rank, same resolver tightens", replaced by the comparison of ends.
- `Work.cs:336`, `:345`: the `always` flag and its verb split, replaced by one parse of a rule-writing verb
  (lifetime, scope, role) beside `Policy.Always` (`Policy.cs:12`).
- `28-words.md`, section 13: the two paragraphs that hand the useless always and the lifetimes to "the next slice".
  `21-gate.md` (the rule's shape, storage, the ledger) and `25-grants.md` (the bound) get the sentences of sections
  1, 3 and 5.

## 7. Size

Every ceiling sits at its measure in `tools/units.json`: Access 381 / 637, Work 2170 / 2279, Lines 2957 / 2894.

| Unit | Production | Tests |
|---|---|---|
| Access | +40 (filter 5, sweep and `EndAsync` 12, `With` 5, `Ended` 5, bound 8, `Valid` and facts 5) | +100 |
| Work | +45 (answers and parse 18, rows 10, words 14, exit 1, fields 2) | +70 |
| Lines | +8 | +25 |
| Kernel, Host, Agents, Views, Page | 0 | 0 |

About 95 lines added and 5 deleted in production, 195 in tests. Access ends near 420 / 735, Work near 2215 / 2350,
Lines near 2965 / 2920; each ceiling is set to the measure at the landing. Size is a signal: Access grows by a tenth
for the slice's one mechanism, and nothing else grows by more than two in a hundred.

## 8. The landing

One. The attributes without the card are dead code, and the card without them has nothing to write.

Behaviours to prove (one test each):

- **Access.** A timed allow decides until its `Until` and not from it on; the dead rule is absent from `Standing`, and
  the next write removes it with one `rule.expired`. A session allow decides only calls of its session, for a pattern
  act and a held act; once the session is not open its rule decides nothing and is absent from `Standing`, and the next write removes it with `rule.expired`. A lifetime on an ask or a deny is
  refused at the write. The bound: a later or removed `Until` over a timed allow is `Wider` and an earlier one passes; a
  writer whose hold is timed hands on within its end and is refused past it or with none; a hold by a session rule
  hands nothing on; root is unbounded. `With` names the stricter matching rule, and allows where there is none. A call
  a dead rule covered carries `Ended` until the sweep. A `decided` fact carries the session and the deciding rule's end.
- **Work.** *This session* writes a rule of the asker's session at the ask's place: its next ask passes with no card,
  another session's is a card, and the session's exit removes the rule. *1 hour* writes `Until` an hour from the press;
  past it the same ask is a card again that says the earlier one ended. A suggestion marked beneath offers once and no
  and names the rule, and a rule-writing verb pressed on it is refused. An asker whose session the ledger does not hold
  is offered no *this session*. The Settings row of a timed rule says its end and of a session rule its session; each
  offers only Remove, which removes it.
- **Lines.** A builder's ask with one part under `ask(supervisor)` and one unmatched reaches root with its suggestion
  marked beneath; with every part unmatched it is not.

Retiring it is a revert. A `policy.json` holding lifetimes then reads them as always (the keys are ignored), so remove
those rows first; say so in the landing's message.

## 9. Decided here, with why (no question is root's)

- **The filter sits where the list is made.** Three calls of one function; `Held`, `Clear` and `Walk` stay as they are.
- **"This session" needs a session that ends.** One rule for every asker. Calling a host's run the assistant's session
  would be a second meaning of the word.
- **Session and time grants hold at the ask's own place.** Three lifetimes times three scopes times each reviewer is a
  menu nobody reads.
- **Two durations, an hour and a day.** The direction says "a time"; a short fixed list (survey idea 5). They are one
  array, and changing them is a one-line change with no stored consequence.
- **The end is checked at the act and swept at the next write.** A late sweep leaves nothing open.
- **The hint of an ended grant is read from the file's dead rule.** One more walk on a decision that is already a card;
  it lasts until the next rule write, which is the limit of the simplest thing.
- **A hold by a session rule hands nothing on.** No writer has such a hold today, and leaving it out is sound.
- **The lifetime check is for `run` cards only.** The other cards cannot meet the gap.
- **No lifetime from the console or the assistant's `set_rule`.** No named need; her writes are then always, which the
  bound refuses where her own hold is timed.

## 10. Rejected

- **Specific-over-general precedence, or an allow that outranks an ask** (the survey's first "not to copy"), to make
  the useless always useful. Strictest wins stays the one order; the exception belongs inside the stricter rule
  (idea 10), on a named need.
- **Expiry by deletion alone, or a timer that deletes.** A missed sweep would leave access open.
- **Automatic cascade**: removing the rules a writer made when its hold ends. D13 stands; the written rule's own
  `Until` is the bound.
- **A cap on root's durations.** Walls are for agents.
- **Permissions carried by the session or the agent** (a token, the harness's run-wide allow, `RoleAsk.cs:62`). The
  gate is in the path of every ask, so the policy stays the one record.
- **A second policy for session grants** (in memory, or a file per session). One list with attributes.
- **Eligible and active, approvals, justification, extend and renew.** One person and a card; the card comes again.
- **A use counter** ("the next three times"). Once is no rule; nothing asks for N.
- **Timed asks and denies.** They lapse into loosenings.
- **`Until` in the key.** Two grants of one pattern would stand side by side.
- **Reading `rule.expired` from the log at each ask** for the ended hint. A log fold on the decision path for one
  sentence; add it if the sentence is missed.
- **A free entry for the time.** A date picker and a parser for a choice two buttons cover.
- **Editing a lifetime in Settings.** Remove, and the next card offers it again.
- **A pattern analysis for "can take effect".** The call at hand is evaluated; nothing is proved about patterns.

## 11. Risks

- **A clock set back lengthens a grant.** The machine's clock is root's own; no defence is written.
- **A session the ledger never records as exited** keeps its rules in force while it is open, as an open session should;
  its exit, when written, ends them with no further step.
- **Root rewrites the card's field** to a pattern that does not match, or that a stricter rule covers. The check is of
  the suggested patterns; what root types is root's, as today.
- **A time grant for the assistant's `configure` at the machine** covers registering a repository for that hour
  (`28-words.md`, section 13): the same consequence as its always, bounded.
- **The ended hint is lost at the next rule write.** Said in sections 4 and 9.

## As built

Built as designed, with these departures. **`Rule`, `Call` and `Decision` take their new fields last, with defaults** (`Until`, `Session`; `Session`; `Ended`), so no caller changed shape; `Call.Of` and `Call.Running` take an optional session. **The card's field is sent by the first always**, not by the first rule-writing act: a time or session grant reads the field, but the always stays its submit, so the field's button is as before. **`Decision.Ended` is read inside `Decide`** (one more walk, only where the decision is not an allow), so the gate's ledger and every caller see it; `Explain` and `With` carry none. **`Question.Ended` carries it to the card** (Work's `ActAsync` sets it from the decision); the ended sentence is three catalogue variants (`work.permission.detail`, its bare form and `work.configure.detail`, each `.ended`), and the beneath card one key, `work.permission.beneath`, which names the rule by Settings' own words. **The Settings row of a rule with a lifetime has no pattern form** as well as no effect menu (only Remove), and Work gives the settings rows a session-title reader. **A row of a dead rule leaves Settings at the next refresh**, which any rule write, a session exit or a use write brings: no timer draws it away. **The assistant's card in a harness ask passes the actor itself** to `Work.ActAsync` through `RoleAsk.Lower` (its id and session), which is what removed the `session:<id>` actor string. **The lifetime verbs' words** are `work.act.session` and the family `work.act.for.<minutes>`. **Lines is the hand-over of the ask** only: no change of the three files `fold-identity` touches.

**Fix pass.** A rule that ends never replaces a same-key rule that is not one that ends the same way (`Gate.Replaces`): the gate refuses such a write over an ask or a deny (`WhyNot` says it before a card's answer stands) and writes nothing over an equal always, and `With` drops such a candidate; replacing or removing an ask or a deny counts as endless in the bound. `With` tries each answer as it would be written, so the card leaves out each answer of `Policy.Offers` (verbs `session`, `for-60`, `always-repository`, `always-machine:<role>`, ...) that would change nothing, and a press of one is refused: the one test, `Work.Takes`, is read when the card is drawn and when it is pressed, with the roles cast and the session open then, never stored (the call is held in memory while the question stands, so a card after a restart offers once and no); the stricter rule is named only where none is left. A builder's ask is tried at the place its question stands at. `Work.ExitAsync` tells the part's asker and ends the grants by the gate's reader of open sessions (clean-5b: no `EndAsync`, no start sweep, no policy lock at an exit).
