# The gate's words and its ledger

> **History (2026-12-19).** The old gate words and ledger of the removed Access unit, whose code is not in the solution. Current truth: [note 36](36-microkernel.md) and [note 39](39-configuration.md).

Slice 1 of the kernel route: Daoris is run as an operating system. A session is a process, one gate decides every outward act
IAM-style, and root is root. This slice gives Access the route's words and the gate its ledger. It touches only Access, Work's settings and
the callers' type names, and adds one refusal at each enforcement point: a deny is refused with no question, and root's press never meets it.

Root is the seat's actor: the window, or a headless host's console seat; no other entry point acts as root. No feature asks whether a caller is root: every act asks the gate whether the caller holds the permission it needs, and that root holds every one is written once, inside the gate, as an attribute of the principal (the seat's actor holds every act at every place, and no rule binds it). An old home's `policy.json` that names the resolver `owner` (the word before this one) is unreadable, as an old shape is: its rules go to root until root writes again.

## The words

| Today | Now |
|---|---|
| `Pdp` | `Gate` |
| `Statement(Principal, Action, Resource, Paths?, Effect, Reviewer?, ...)` | `Rule(Role, Act, Pattern?, Place, Paths?, Effect, Resolver?, Made, By, Used?, Uses)` |
| `Request` (two forms: `Act`, `Harness`) | the kernel's `Act(Kind, Role?, Actor, Place, Session?)` with a `Command?` and `Paths?`: one form |
| `Effect { Allow, Review, Root }` | `Effect { Allow, Ask, Deny }`; an ask names its resolver, a role or `root` |
| `daoris:<kind>`, `daoris:*`, `permission.ask` | `land`, `ask.part`, `run`, and `*` |
| `Evaluate` | `Decide` (writes the fact) and `Explain` (the same walk, writes nothing: Settings and a re-check read it) |
| window: statement, action, effect | Permissions 权限, Rule 规则, Act 操作 |

## Acts: only those with an enforcement point

Searched by name across `src/`, each of the twelve of the closed list: ten have no enforcement point (`work.done`,
`work.accept`, `task.approve`, `work.recover`, `release.start`, `publish.outside`, `spend.money`, `direction.set`,
`check.narrow`, `command.change`); their rules were settable and nothing obeyed them. They go with their catalogue words.
What stays:

- `land`: a landing's paths (Delivery, through `IReviews.Resolver`);
- `ask.part`: work for another repository (Lines' `ask_part`, through `Work.PartAsync`; named `ask.quest` before slice 3, `23-part.md`);
- `run`: a harness's ask to run a command or a tool (Lines' `RoleAsk`). A rule for it carries a `Pattern` of argv tokens, as
  today. The file tools are `run` patterns too, so a distinct `write` has no point of its own and is not kept.

`write`, `reach`, `spend`, `open` and `configure` have no enforcement point today and are not kept; each comes with the slice
that builds its point (`open` is not kept, `ask.part` being the one act for calling another repository, and `configure` is a held act, D13; `reach` and `spend` come with the scheduler's). A rule
of act `*` applies to every act that carries no pattern (today's `daoris:*`).

## The prefix and the two forms

The `daoris:` prefix and the two forms go. The verb tells what a rule is about, so the prefix says nothing more, and one
`Act` (`34-acts.md`; it was `Call` here) carries what either form carried: a `Command` of argv parts for a `run`, `Paths` for a `land`. What matches still differs by act (a part
against a pattern, a path against a glob); that is the walk's one branch on the act, not a second form. A pattern belongs to
`run` alone, paths to `land` alone, both refused at the write otherwise, so a pattern is never mistaken for an act.

## Roles

A rule names a role or `*` for any act; the restriction of Daoris acts to `*` is deleted. A call carries the role of whoever
makes it: the builder for a landing and a part of a line. Work's question carries it as
`Question.Principal`, so the re-check at the question reads the same call.

## Effects

- `allow`: done, nobody asked;
- `ask(resolver)`: the resolver answers, a role's holder or `root`;
- `deny`: refused, nobody asked. It is the strictest, and never refuses root: root is not evaluated, and a press of root
  on a card, a row or the console is never refused by a rule.

Strictest wins: allow, then ask of a role, then ask of root, then deny. No matching rule, an act outside the list and an
unreadable policy are `ask(root)`. The wire words of a row stay `none`, `role:<r>`, `root`, and `deny` is new.

At an enforcement point a deny is a refusal with no question: a permission ask is denied, a quest is not published, a
landing's run stops. Delivery reads it through the port as the resolver `deny` (`IReviews.Denied`).

## The ledger

`Decide` appends one `decided` fact to the decisions' log (`decided.jsonl`) per decision: role, actor, act, place, paths, effect,
resolver, reason, the deciding rule's key, the caller's session and the deciding rule's end. A plain allow of a `run` writes none (its use is counted on the rule, as before):
it is by far the most frequent decision. `Explain` writes none. `IReviews.Resolver` is read on every look at a run's
requirements, so it explains; Delivery asks it once at the act's start with a subject, the run and its candidate, decided `again`, and the gate writes one fact for each
subject and rule, so a recheck, a conflict answered or a retry writes none again (the set of those subjects is kept in memory: a restart may write one more). A denied landing stops there.
No seed rule names the home folder: a builder stays out of it only because nothing allows a builder there (its allows are its repository's files and its own served tools, a shell asks root), and a shell a person grants would reach it, accounts included.
An agent's act is decided under its question's asker, a subject of its own that is never decided again, so nothing of it is kept: the set does not grow with every ask.

## Storage

`policy.json` is `{ revision, rules }`; a rule may carry `until` (an instant) and `session` (an allow's end, `29-lifetimes.md`: both absent on an always, so a policy written before them reads as always).
The gate reads every rule list through one filter (`Alive`: not past its `until`, its session open, and every session's or the call's own), checks the end at the act and sweeps dead rules at the next rule write; no timer runs. There is no reader of the old file (compatible-builds), and it is never read as the starting
rules, which would loosen what its root restricted: a file of `statements` is unreadable like any malformed one: every call goes to root, no write is taken, and the file is mended by hand. The rules' facts, in `rules.jsonl`, are `rule.made`, `rule.changed`, `rule.removed`, `rule.expired` (a rule whose time or session ended, swept at the next write),
`policy.unreadable` and `policy.restored`; the decisions are `decided` facts in `decided.jsonl`.

## Starting rules

`* * machine allow`; `builder ask.part machine ask(supervisor)` (any other role's parts are allowed: the seed names the role it was written for, D14); `* land machine ask(root)` for `daoris.json`, `daoris.lock`, `**/.claude/**`, `**/.codex/**` and `.mcp.json` (the declaration and an agent's own project settings, so a builder cannot loosen its own agent's permissions or MCP servers unasked);
the builder's sixteen `run` allows.

## What the gate decides

Daoris's own acts (`land`, `ask.part`, and later `spend`) for every session, and commands only for roles
cast `ask`. This is today's behaviour, kept as root’s answer to Q1.

## Behaviours (one test each)

1. The starting rules reproduce today's outcomes under the new words, and an act outside the list is `ask(root)`.
2. The strictest matching rule decides: allow, ask(role), ask(root), deny, whatever the place or paths.
3. A rule names a role for any act; `run` rules apply to their role or `*`.
4. A `run` pattern and a `land` path apply as today; a match that overruns applies only where its rule is stricter than allow.
5. Deny refuses and names its rule; root's write is never refused.
6. Each decision but a plain allow of a `run` is one `decided` fact; `Explain` writes none.
7. A `policy.json` of no such shape (the old `statements` among them) is unreadable: every call goes to root and Settings says so, never listing the starting rules as standing, until it is mended by hand; a reserved resolver in a file is unreadable too.
8. Root writes a rule at once, one fact each; a caller without `grant` changes nothing (D13); malformed rules are refused.

## Size

Measured, and the ceilings sit there: Access 326 / 351 (from 298 / 252: the deny, the ledger, the unreadable old file and their tests), Delivery 1922 / 2031,
Lines tests 2458, Work 2369 / 1902 (the dead act words and rows went; the catalogue test, the role on a rule's row, the unreadable row and root’s press past a deny came),
Host 1291. Each is only the measured number.
