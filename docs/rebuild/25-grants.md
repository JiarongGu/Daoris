# Grants: no owner, no guest, only the permission and the right to hand it on (D397)

The owner's rule: there is no owner or guest, only whether you have the permission and whether you may hand it on. Daoris is ABAC in IAM's shape
(`21-gate.md`): this slice turns every "is this the owner?" into "does the caller hold this act?", decided by the Gate, and lets a rule give a role the act
`grant`, which hands acts on within a boundary.

## The model

- **Root** is the owner's actor of any epoch, as `Actors.Get` resolves it: the one `Owner` actor that opening the actors mints, which the window's seat and the console use; `Actors.Mint` refuses the kind, so nothing else mints one.
  It holds every act, in one place: `Gate.Holds`, and `Gate.IsRoot` (`IPermits.IsRoot`) is the one question that is not an act, asked where a decision is skipped for root (`Work.PartAsync`'s `ask.part`, the separation of an answer) or a record names the owner. No other code compares an actor's kind
  to the owner. A rule never denies root and the gate never evaluates rules against it, so root is never locked out; its writes are bounded by nothing.
- **Anyone else** holds an act only where a rule grants it: an `allow` rule of that role (or `*`, any actor that has a role) for that act, at a place covering the
  call's, and no `deny` rule matching (deny is the strictest). An actor with no role, the anonymous pipe among them, holds nothing: it reads rows, which is no act.
- **Acts of the held kind** (below) are named exactly. A rule of act `*` never grants one (the starting `* * machine allow` is the Daoris acts' alone), and a rule on one
  names no pattern, no paths and no `ask`: it grants (`allow`) or takes away (`deny`). The Daoris acts (`land`, `ask.part`) and `run` stay the gate's decisions, as before.
- **The port.** Units outside Access ask `IPermits.Holds(actor, act, place)` (Kernel; the Gate implements it), so a unit that checked a kind now asks for an act and
  names no gate type; a test hands it a fake.

## The acts

| Act | Held to | Was |
|---|---|---|
| `operate` | press the seat's rows and type the console's verbs (anything but reading rows) | Host `Verbs.cs:35`, `ViewService.cs:231`, the assistant's desk `Desk.cs:100` (the desk is reached only through the views' press, which asks for `operate`: its own check was the same one twice, and it keeps only a press with no caller) |
| `configure` | press a setting: a machine's seat, a builder's mode, a rule's row | `SettingRows.cs:183,212,238` |
| `grant` | write or remove a rule (bounded, below) | `Gate.cs:199` |
| `answer` | answer a question that is not one's own to answer, and press its card | `Questions.cs:281-291` (once, for every channel; the card's press and the console reach it) |
| `close` | close a quest with nothing landed: finish a line, stop a whole line, stop a run (each checked once, where its press enters, at the line's or run's repository place) | `Line.cs`, `Lines.cs`, `Delivery.cs` |
| `interrupt` | say a word at a level, or send a queued word now, which interrupts a turn; the turn it stops is recorded under that actor | `Lines.cs`, `Line.cs` (was root's alone) |
| `plugin.switch` | switch a plugin on or off | Plugins (host verbs and rows) |
| `plugin.accept` | add a plugin, accept or apply an update: grants its surface | Plugins |

`stop` the brief named has no check of the owner today (a stop is a press, `operate`), so it is not added. A check that needs another act adds it here.

## The grant to grant

A rule may give a role `grant`. A caller that is not root writes or removes a rule (`SetAsync`, `RemoveAsync`, `ChangeAsync`) only under one bound (D401, `28-words.md`), which classes each change by its own rule's key. A **tightening** (an added ask of the owner or deny, the removal of an allow, a replacement of strictly higher rank) passes for a holder of `grant` at the rule's place with no rule of its own role or `*` stricter than allow for `grant` there or at any place below it. Everything else is a **loosening** (a lower rank, the same rank put to another resolver, the removal of an ask or a deny, a new allow or ask of a role): of a held act it passes only where the writer holds that act at the place, with no restriction of its own on it there or below; of a pattern act (`run`, `land`, `ask.part`, `*`) it is root's alone (`Refusal.Wider`), because whether one pattern lies within another cannot be checked soundly, so delegating one waits for a named need. The owner's card for `grant` answered yes (`granted`) satisfies the first condition for that write only; the rest still applies. Root's writes meet no bound. Writing `grant` itself is bounded the same way.

Revocation removes the role's `grant` rule and nothing more: the rules it wrote stand, each with its `By`. Revoking those is a removal like any, by root or a holder.

The assistant is a role like any: it holds `configure` or `grant` only by a rule. None is seeded, so her first `configure` is the owner's card (D401).

## Refusals

A refusal says the caller has no permission for the act (`work.refused.permission`, `views.refused.permission`, `agents.desk.refused.permission`, `plugins.refused.permission`, and
the host's and the lines' own sentences), in English and Chinese, naming the act. The catalogue words that said "only the owner", or framed a refusal as who the caller is
(`work.refused.channel`, `work.refused.owner-only`, `views.refused.channel`, `agents.desk.refused.owner`), are deleted; the access refusal `Channel` becomes `Permission`.

## Holding an act is not being root

Only root skips a decision. A holder of `answer` still meets `Separation.Allows` (it never answers a check or review of work its own session made), and a builder's part is still decided for `ask.part`, so the supervisor's review and a deny stand. Without `answer`, the question's bound session answers, as before. A machine number needs `configure` like every other setting. A record names who acted: only root's word is the owner's and locks an account pick, and a word carries a level only for an actor holding `interrupt` (root, or a rule at the line's repository place); any other actor's is recorded under its role (else its id), and a stopped turn names whoever pressed.

## Behaviours (one test each)

1. Root holds every act; anonymous holds none; a role holds an act only by a rule of its own or `*`, never by an act `*` rule, and a `deny` of the act, or of `*`, takes it from every role it names.
2. A deny on `configure` for `*` does not stop root: its writes and its holds pass.
3. A holder of `grant` (with no restriction of its own on it at the place or below) tightens any role; it loosens a held act only where it holds that act, and the loosening of a pattern act is root's alone (D401); root's write is unbounded.
4. Removing a role's `grant` leaves the rules it wrote, with their `By`.
5. A rule on a held act with `ask`, a pattern or paths is refused at the write.
6. Work: a settings press, an answer and a close refuse a caller without the act, saying so, and pass one that holds it.
7. Plugins: add, accept, switch refuse without the act, pass with it; Host and Views: a caller without `operate` is refused everything but rows.

## Size

Measured, and the ceilings sit there: Kernel 2075 (`IPermits`, `Acts`), Access 343 / 485 (the held acts, `Holds`, the boundary and their tests), Work 2355 / 2106, Plugins 833 / 780, Lines 2933 / 2585, Views tests 1433, Host tests 1096. Each is only the measured number.

## Found and not converted

- `Line.cs:667`, a hand-over of an account the owner picked, compares the speaker's name (`owner`) to say whose pick stands; it is a lock on a choice, not a permission, and stays until the picks are rules.
- `Line.cs:882` words who answered a builder's `say` (the owner or the supervisor) by the answerer's id; it labels, never refuses.
