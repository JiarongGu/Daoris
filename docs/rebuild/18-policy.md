# One policy, in IAM's words

> **History (2026-12-19).** The old Access unit as one policy in IAM words, removed on 2026-12-15; its code is not in the solution. Current truth: [note 36](36-microkernel.md) and [note 39](39-configuration.md).

> The Access unit was removed on 2026-12-15 at the end of layer 3. Git history keeps its code and tests.

Root, 2026-12-03: what Daoris built is attribute-based access control (ABAC), in the shape of AWS IAM. Root is
root. A role is an attribute of a request, never an identity with logic of its own. Use IAM's nouns in the code. Today
Work keeps two lists:
- the **risk rows**, which judge Daoris's own acts by kind (`RiskRow`, `Class`, `Judge`);
- the **ask rules**, which judge a harness's permission asks (`AskRule`, `Permit`).

They differ in precedence, defaults, keys and write paths for no reason root needs. This slice makes them one
policy: one list of statements, one evaluation, one write path. The behaviour root sees stays, except where noted
below.

## The model

Since `21-gate.md` the words are `Gate`, `Rule`, `Call` (later the kernel's `Act`, `34-acts.md`) and the effects allow, ask(resolver) and deny; the section "After `21-gate.md`" at
the end wins over the lines below where they differ.

```
Rule(Role, Act, Pattern?, Place, Paths?, Effect, Resolver?, Made, By, Used?, Uses)
Act(Kind, Role?, Actor, Place, Session?) { Command?, Paths? }   // what is being decided: the kernel's, once Access's Call
Decision(Effect, Resolver?, Rule?, Reason)                // what the evaluation says
enum Effect { Allow, Ask, Deny }                          // an ask names a role or root; deny is the strictest
```

**Principal** is a role, or `*` for any role. A statement written for a role applies only to requests made in it.

**Action** is one of two forms:
- a Daoris act, named `daoris:<kind>` (`daoris:line.land`, `daoris:quest.publish`, `daoris:policy.change`), or
  `daoris:*`;
- a harness tool or command pattern, as the ruler writes it today (`Bash(npm test *)`, `Edit {repo}/**`,
  `mcp__daoris__commit *`).

A request carries one action, or, for a compound command, one per lowered part.

**Resource** is the place: `machine`, a group, or a repository's `machine/<group>/<name>`. A statement covers its place and
every place under it.

**Paths** is the one condition. It holds globs that must match one of the request's paths, as the landing rows do today,
including the glob timeout that applies only on a statement stricter than Allow.

**Effect** is one of:
- `Allow`: done, nobody asked;
- `Review`: the review of a request (a permission ask, a landing, a quest): the `Reviewer` role's holder answers, never from a session that made the work (separation of duties, D12: `Separation.Allows`); a check, of a result (a gate, a reader, a holder reading a change), is the same rule under another name;
- `Root`: root answers.

`Made`, `By`, `Used` and `Uses` are kept on every statement, seed or not: they are what tidying reads (IAM's last
accessed).

## Evaluation (one walk, IAM's)

1. Collect the statements whose Principal, Action, Resource and Paths all match the request.
2. **The strictest effect wins**: Root, then Review, then Allow. This is IAM's explicit deny overriding allow, with
   Daoris's three effects. For a compound command, each part takes its strictest statement and the strictest part
   decides, as the ruler does today.
3. **No statement matches**: Root. This is IAM's implicit deny, here "ask root". The same holds for an action no
   statement names and for an unreadable policy file.

What changes from today, on purpose:
- **Precedence.** The rows' "narrowest place wins" goes. A repository statement can no longer loosen a machine
  statement; to loosen, root narrows or removes the broad one. One rule for both lists, and IAM's.
- **Defaults.** "No row is none" goes. Daoris's own acts pass because a starting statement allows them, and that
  statement can be edited or removed like any other.

## Starting statements (written out with the file's first write; root's to change or delete)

- `* daoris:* machine Allow`: Daoris's own acts pass unless a stricter statement says otherwise (today's "no row is
  none").
- `* daoris:quest.publish machine Review supervisor`.
- `* daoris:line.land machine Root`, Paths `daoris.json`, `daoris.lock`.
- The builder's sixteen allows at machine, as `Seeds` holds them today: the file tools in the copy and the nine served
  tools.

## One write path

Root's presses write at once:
- a Settings edit;
- an Always answer;
- a console line;
- a held Remove.

The proposal, digest and accept ceremony goes. It was built for an assistant that proposed and an root who confirmed,
and today it makes root accept its own change. The walls are for agents, not root. A future grant (`daoris:policy.change`
allowed to a role) lets that role write statements directly; a role without it asks, as for any act.

Each write appends `statement.made`, `statement.changed` or `statement.removed`, naming who made it and the old and new
statement. These are the only facts kept, because tidying and Undo read them. `risk.unreadable` and `risk.restored` stay,
renamed `policy.unreadable` and `policy.restored`.

## Storage and the window

**Storage.** One file, `policy.json` (`{ revision, statements }`), replaces `risk.json`. There is no reader of the old file
(compatible-builds): a home starts again from the starting statements.

**Settings.**
- One list of statements, each with:
  - its action;
  - its place;
  - its paths;
  - its effect, with the reviewer for Review;
  - who made it, when, its uses and when it was last used;
  - the Edit and Remove acts.
- Each Daoris act kind keeps today's per-kind choice row (`risk/<kind>` becomes `policy/<kind>`). That row is the form
  that writes the machine statement without paths for that kind, so there are not two stores.

**The card's Always menu** stays as it is, and writes a statement.

**The console** writes the same statements: `policy set <action> <place> <effect>[:<reviewer>] [paths…]` and
`policy remove …`. There is no `accept`.

**Catalogue words** say statement, action, place and effect in English, and 语句, 动作, 位置 and 效果 in Chinese. The
effects read 直接放行, 交给某角色审 and 问 root.

## Code names (IAM's nouns)

| Today | After |
| --- | --- |
| `RiskRow`, `AskRule` | `Statement` |
| `Act`, `PermissionAct` | `Request` |
| `Class` | `Effect` |
| `Verdict` | `Decision` |
| `Judge`, `Permit` | `Evaluate` |
| `RiskFile` | `PolicyFile` |
| `Starting`, `Seeds` | `Starting` |
| `Proposal`, `RiskPick`, `OpenProposal`, `PolicyFact` | deleted |
| `Kinds` | `Actions` (the closed list of Daoris acts; a statement naming an unknown one is refused) |
| `Pathed` | stays: only `daoris:line.land` takes Paths |

The enforcement points (`IReviews.Resolver`, Lines' `RoleAsk`, Work's `PartAsync`) ask `IWork.Access`, the one decision point, and change only their type names.

## Behaviours (one test each)

1. The strictest matching statement decides. With none, root does: an act, a command, an unknown action and an unreadable
   file each go to root.
2. A Principal statement applies only to its role, and `*` applies to every role.
3. A Paths statement applies only when one of the request's paths matches, a renamed file under both names; a glob that
   overruns applies only when it is stricter than Allow.
4. The starting statements reproduce today's outcomes:
   - an act with no other statement passes;
   - an act the list does not name (`policy.change` among them) goes to root;
   - a quest goes to the supervisor;
   - a landing that changes `daoris.json` goes to root;
   - a builder's file tools in its copy and its served tools pass.
5. Root's Settings edit, Always answer and console line each write a statement at once, with a `statement.*` fact, and
   uses are counted.

## Rejected

- **Two lists with two precedences.** No root need was served by the difference.
- **"Narrowest place wins".** It is not IAM, and it lets a narrow statement silently loosen a broad one.
- **The proposal and accept for root's own changes.** Walls are for agents.
- **A deny effect now.** Nothing asks for it yet. It is the first thing to add when one does.
- **IAM's JSON policy language.** Its nouns are enough.

## Architecture (root’s direction, 2026-12-03; it wins over the lines above where they place the policy in Work)

With the concepts separated, the permission system is a module of its own and units stop adding checks. The unit is `src/Daoris.Access`, reading Kernel alone, in the
names of XACML and Cedar (their semantics, no library: the evaluator is small and the repository keeps few outside dependencies):

- **PDP, the policy decision point: `Daoris.Access`** (class `Pdp`). It holds `Statement`, `Request`, `Decision` and `Effect`; `Evaluate`, whose combining algorithm is
  strictest-wins (Cedar's forbid-overrides, XACML's deny-overrides, with three effects); the `policy.json` store; the starting statements; the `statement.*` and
  `policy.*` facts; and the write path with its root-channel check. It is pure evaluation and its store: no question, row or words of another unit, and a refusal is a code
  (`Refusal`) the caller says in its own words.
- **PEP, the policy enforcement points: the callers.** Work keeps the asking (a review or root decision becomes a question, as before) and `IWork.Access` hands the one
  decision point on; Delivery asks through its port (`IReviews.Resolver`, which Work answers); Lines asks for a harness ask and a quest's publishing; Host's verbs
  write. None of them evaluates for itself.
- **PIP, the policy information points: the attribute providers.** Since `34-acts.md`, Sessions' `Patterns` reads a harness ask into the act's argv (lowered by
  the kernel's `Shell`), Sessions' `CopyArea` fills the work-area port the `{repo}/` places are read through, and a landing supplies the paths it changes; Access matches the act
  and reads no repository.
- **PAP, the policy administration points: the writers.** Settings (drawn by Work's `SettingRows`, so the window's rows stay where they are) and the console's
  `policy set` and `policy remove` write statements through `Pdp`; the card's *Always* is the same write.
- **Layering.** `access` references Kernel only; `work` and `lines` may reference `access` (`tools/references-census.ts`). The ceilings in `tools/units.json` are
  measured from what moved: Access 298 / 252, and Work's fall to 2387 / 1768 (on top of rail-everywhere).
- **Moved with it.** `Globs` (the one glob) is Access's, as Lines' patterns and the statements' paths share it. The Views domain `risk`, the row kinds `rule` and `setting`
  and the per-kind row's class words (`none`, `root`, `role:<r>`) stay as the window groups them; renaming them is the window's own slice.

## Not yet

- A review effect on `daoris:line.land` is enforced (D12): `IReviews.Resolver` returns `root`, the statement's role, or null, and Delivery appends the role as a requirement (folded into a declared requirement or gate of that name), answered under the review rule.
- The rule facts are in `rules.jsonl`, the decisions in `decided.jsonl`; an old home's `policy.jsonl` (proposal lines) and `risk.json` are never read (compatible-builds).

## Size

Measured: Access 298 / 252, and Work from 2731 / 1973 to 2387 / 1768 (on top of rail-everywhere) (the policy and its proposal machinery left Work; its tests moved or were rewritten, not added). Ceilings sit at the measured numbers.

## After Fable's review (2026-12-03); these lines win over those above
1. **Two forms, never crossing.** A statement whose action starts `daoris:` matches only a Daoris act's request; any
   other matches only a harness ask's request. An root’s broad `*` pattern never catches a Daoris act, and a harness tool
   named `daoris:x` never matches `daoris:*`.
2. **Unknown acts.** Evaluate checks the closed `Actions` list first. An unknown act is root’s, with the `unknown`
   marker that `Work.cs:136` reads, before any statement (so `daoris:*` Allow cannot pass it).
3. **What strictest-wins drops, said in full.** It loses three loosenings: narrowest place, exact kind over `*`, and a
   paths statement over a pathless one. "Root for every landing except `docs/**`" can no longer
   be written. Exceptions come later as an "except" condition if root asks; no second precedence rule. Settings shows,
   on a statement another overrides, which one does (`Decision.Statement`).
4. **Overruns, one rule.** A Paths glob or a harness pattern that overruns its time matches only where the statement is
   stricter than Allow. Patterns.cs:163 today never matches, so an Root statement there silently drops.
5. **Root is never evaluated.** Delete the judgement of root’s own `agent update` (Verbs.cs:140-144). Root's
   presses go through the channel check alone.
6. **The check moves to the writes.** With accept gone, every direct write asks the gate (D13: `configure` for a setting, `grant` for a rule):
   - Settings presses check it, as `Mode` does (SettingRows.cs:183);
   - the console's `policy set` and `policy remove` carry `by` (Verbs.RunAsync already limits verbs to the seat);
   - `RuleAsync` checks it too.
7. **YAGNI, cut.**
   - No `daoris:policy.change` statement: the wall is the channel check until grants exist.
   - `Uses` and `Used` are counted on the harness path only, since the act judge is polled while rows are built.
8. **Principal.** Daoris-act statements are `*` only in this slice, and no act call site passes a role. Harness statements
   keep the asking role.
9. **Statement identity** is one key: (principal, action, resource, paths). Writing the same key again replaces the
   statement, and its made, by and uses start afresh.
10. **Request's shape.** `Request(Principal?, Actor, Action: string, Parts: predicates?, Resource, Paths?)`:
    - a Daoris act carries its action name;
    - a harness ask carries the action `permission.ask` and the lowered parts' predicates (later the act's argv, which Access matches: `34-acts.md`).
11. **The per-kind row in Settings** shows that kind's decision at the machine with the statement that gave it,
    `daoris:*` included. Choosing writes or replaces the machine statement for `daoris:<kind>` without paths; clear removes
    it, and `daoris:*` applies again.
12. **`Decision` keeps feeding `Question.Named`** (Work.cs:138), as `Verdict` does.
13. **Same-commit records.** Rewrite 06-work.md (26-33, 69-70, 111-166, 182-183) and
    08-host.md:49, and fix the usage strings at HostApp.cs:14 and Verbs.cs:57. The `policy` fact log, the `work.policy.*`
    words and the digest, stale and proposal refusal words go. Rewrite JudgeTests, PortTests (76-96), SettingsTests
    (27-207) and Lines Support.cs (80-81).

## After `21-gate.md`; these lines win over those above
1. **Words.** `Pdp` is `Gate`, `Statement` is `Rule`, Access's `Request` is `Call` (later the kernel's `Act`, which Access matches), `Evaluate` is `Decide` (writes the fact) and `Explain` (writes none).
2. **Acts.** `land`, `ask.part` and `run` (a command or a tool, with a `Pattern`), and `*` for every act with no pattern. The ten acts nothing enforced, the `daoris:` prefix, the
   two forms and `Pathed` are gone: paths belong to `land`, a pattern to `run`. "Two forms, never crossing" holds as a rule of `run` meeting only commands.
3. **Roles.** A rule names a role for any act; the `*`-only restriction on Daoris acts is gone, and a call carries its role.
4. **Effects.** `allow`, `ask(resolver)`, `deny`; strictest wins: allow, ask of a role, ask of root, deny. A deny, rejected before for want of an asker, refuses with
   no question and never refuses root, who is not evaluated.
5. **Ledger.** One `decided` fact per decision but a plain allow of a `run`, in `decided.jsonl`, a log of its own; `rules.jsonl` holds the rule changes. The file is `{ revision, rules }`; a file of any other shape (the old `statements` among them) is unreadable until it is mended by hand.
6. **Size.** Access's ceilings are the measured ones, set in `tools/units.json`.
