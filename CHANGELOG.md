# Changelog

All notable changes to Daoris are recorded here. Entries are written under `## Unreleased` and stamped
with the version and date at release.

Changes before the rebuild (D379) are in the reference area's copy of this file (`local/reference/CHANGELOG.md`).

## Unreleased

- A rhythm clean-up after four kernel-route slices: a close with nothing landed needs the owner's actor (the check compared a string Lines itself supplied), a requirement is a check or a review by an attribute set where the requirements are made (`Need.Review`), so a role's review keeps its yes across a merge and is drawn as a review; a line reads its quest from the ledger and `rows` reads the views service's snapshot, neither waiting on a clock; the builder is no longer told a commit trailer (nothing in production set it); the dead options, aliases, `NobodyAnswers`, `ILines` and the second seat table, place resolver and doctrine runner go.
- A line's own asks (a stall, a part that could not open, a provider that kept failing, a builder's `say`) and a builder's grant to the owner go through Work's one question, as the permission ask already did (the kernel route's slice 4, `docs/rebuild/24-asks.md`): `ISupervision`, `NobodySupervises` and `SupervisorQuestions` are gone, and the line's four ask facts are one `Requested` and one `Replied`. A holder that fails to answer makes its question the owner's at once; nobody above it is asked in its place.
- A builder's `ask_part` (the `quest` tool, the kernel route's slice 3, `docs/rebuild/23-part.md`) is one request and one reply on the bus: its act is `ask.part`, a part that would close a cycle is refused, and how it ended (the landed reference, or why it was given up) reaches the asker as its next word, across a restart. `LinkAsync`, `Linked` and `LinesOptions.StartQuest` are gone; `RequestEnd` is `Reply` with its evidence.
- The gate has the kernel route's words and a ledger (D396, `docs/rebuild/21-gate.md`): `Pdp` is `Gate`, a statement is a `Rule`, a request a `Call`; acts are the verbs `land`, `ask.quest` and `run` (the ten acts nothing enforced are gone from the rules and Settings, and so are the `daoris:` prefix and the two forms); a rule may name a role for any act; the effects are allow, ask (a role or the owner answers) and a new deny, which refuses with no question and never refuses the owner's press; and every decision but a plain allow of a command is a `decided` fact. The window says Permissions, Rule, Act. `policy.json` changes shape with no reader of the old: a home starts from the starting rules and the grown answers are given again.
- A role at a place and who fills it is one record and one port: `Seat` and `ISeats` (the kernel route's slice 2) replace `Holder`, `Casted`, `Seated`, `CastSeat`, `CastRow`, `CastOffer`, `MachineCasting`, `DeskSeat`, `ICasting` and `ICastSetup`, with no change to `casting.json` or to what a seat does. A workspace is a *group* (分组), not a *room*, in the code, the policy card's scopes (`always-group`) and the window's words.
- Separation of duties is written once (`Separation.Allows`, D395): neither a check (of a result) nor a review (of a request) is answered from a session that made the work, a hand-over or a helper keeping its part's session; a run's makers are the parts of the line that holds it, and a check of a run whose makers are not known is the owner's; a Review statement on a landing is enforced as a requirement; Delivery's readers follow the declaration alone, and set-up's family warnings are gone.
- Cleanup of what nothing used: Copies no longer saves or restores on request (return, settle, switch and discard still write saves) and no longer
  walks a slot's files for a byte budget nobody set; the plugins' own owner check is gone (the host's verbs and the views' seat make it); the agent
  door has no allow-for-the-run verdict, and a question to an agent goes through `IInquirer` alone, Delivery's reader included; Kernel lost
  `EndStrays`, the job's `Holds`, `LinePeer.Notify` and the fact log's `Unreadable`. A reader is now of another family than the agent the repository's
  casting names as its builder (the default builder where none is cast), a lock file names its holder's start time so a reused pid is not taken for it,
  and a composer's press runs as the actor who pressed. The repositories list is written through the kernel's file store.
- Daoris's permission rules are one policy in IAM's words, decided by a new unit, `Daoris.Access` (D394): statements of a principal, an action, a place, optional paths and an effect (allow, review by a role, owner); the strictest matching statement wins and the owner decides where none matches. It replaces the risk rows and the ask rules (`risk.json` is no longer read: a home starts again from the starting statements, written to `policy.json`). The owner's edits in Settings, the card's *Always* and the console's `policy set` and `policy remove` write at once, with no proposal and accept (`policy propose` and `policy accept` are gone), each a `statement.*` fact; the owner's own `agent update` is no longer judged. A repository's statement can no longer loosen a machine one, and a command pattern that overruns its time now applies where its statement is stricter than allow.
- The rail stands on every place, and the strip's rail toggle with it. A session and an ask have two tabs, their cards and the Daoris assistant; every other place's rail is the assistant
  alone, so the assistant is one key away from anywhere (Ctrl+Alt+I, or the palette's *Ask*, which sends the words and opens the rail on her). The tab is one choice kept for the window. The rail stands
  beside the pane only where the reading column fits (92.75rem with the side panel, 74rem without it), else it is the modal sheet. Her send carries the place in view, which she is told in her turn, her
  composer has its own placeholder, and Settings casts her (agent and account) at the machine. The `#desk` place is gone, with its side link.

- The front desk is the Daoris assistant (D393): a role, `assistant`, cast at the machine (the casting's `desk` row is no longer read). Its tools now act when called (add a repository or an account, sign in, set a set-up value or cast a role into the draft, apply the plan) through the writers the window uses, and tell the agent what was done or the refusal; the proposal cards are gone. Its harness runs in the mode its casting row says, and its permission asks go through the one ruler and rules of a builder's ask, for the role at the machine (a rule answers, else the owner's once / always question), where all were denied before.

- A landing that changes `daoris.json` or `daoris.lock` now needs the owner, judged from its paths by the home's risk record (D392): a risk row may carry `paths`, the record starts with rows (that and the supervisor's quest publishing) the owner may change or delete in Settings, a landing's row with paths standing beside its pathless class, and the console proposes rows as picks, and the owner condition in the declaration is gone.

- The window says each card in the owner's language and local time: an evidence well is captioned by its kind even when cut (a landing's commit is no longer
  captioned as a permission request), exit and vacancy details and "who waits until when" show the time in local time, a long Chinese detail is no longer
  cut mid-sentence, and a Codex file-change ask shows its title as a line of its own. A permission ask's `cwd` counts only from Codex's `exec_command`, and a search of the
  copy's root is inside the copy.

- The builder role has one name, `builder` (`CastRoles.Builder`): a casting row, a risk rule or an actor scope written with the old role `build` is not read
  (compatible-builds); write it again as `builder`. Its harness mode is picked in set-up and Settings' Roles.
- A vacant question shows on Home and the strip, and a casting change walks it again; the owner's stop of a run sends it back to its builder; a builder's
  `done` lets Finish end a line with nothing to land; a stopped line's tidy keeps its unlanded branch and says so.

