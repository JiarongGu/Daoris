# Wave 4b: setting a repository up (window slice 12)

The owner adds a repository in the Studio and makes it ready for work without editing a file by hand: the choices, the
plan, then Apply, each step with its outcome, each setting on the thing it is about. The behaviour and the words come from
the earlier window's set-up (choices, a review, Apply with each step's outcome, a value's source with its *Clear*); its
weight stays behind (workspaces, driving, adoption quests, presets, receipts, acceptances by blob).

## The choices

A repository's line in the Studio opens its set-up (`repository/<name>`, a place of the Studio's), one setting row per value:
- **How work lands**: the line (`delivery.line`, default `main`) and whether to push it (`delivery.push`, default no).
- **The checks**: `gates`, one `name: command` a line; none by default.
- **Who reads the changes**: `delivery.readers.families`, picked among the families of the agents the home knows, each by its name ("Anthropic (Claude)", "OpenAI (Codex)"), never typed; a declared list none of them is shows as written; none by default.
- **Generated paths**: `delivery.generated`, one glob a line.
- **Daoris's doctrine**: whether to run `daoris apply`; yes where the repository holds a `daoris.lock`, and then fixed:
  nothing un-adopts it, so neither *No* nor *Clear* is offered.
- **Who drives**: the builder, the reader and the supervisor at the repository's place (`machine/<name>`) in `casting.json`,
  each an agent with *any account* or one of its accounts that exist. A role no row covers is vacant. The builder, where somebody holds it, has its
  harness mode as a choice of its own (`mode/builder`: its own settings, full access or ask), written to the place's row with whoever holds it; `own` is never written, and a change applies from the builder's next part. The modes' names are the
  kernel's catalogue's (`mode.own`, `mode.full`, `mode.ask`), which Settings uses too.

Each row says where its value comes from: the repository, the machine's casting (for this repository, or at a wider place),
Daoris's default, or the owner's choice that Apply writes. *Clear* sets the default back; on a casting row it removes the
repository's own row, so the wider one covers the role. The choices are a draft the host holds until Apply.

## The plan

Delivery's (`Setup`) computes it in C#, and judges it: what each value is and where it comes from, what changes, what stops
it, and whether Apply is offered; nothing is written. It is read again only where the draft, the checkout's branch and tip,
its `daoris.json` or `daoris.lock`, or the casting of its roles moved; Apply reads it again whatever.
- **The changes**: `daoris.json` before and after, in full, written only where a value differs, indented, every other key
  kept (a repository with none is given one at every default, naming its line and whether it is pushed, so the first set-up always has something to apply); the doctrine's files, from `daoris apply --plan`, as one list; each casting row that changes. A pick writes the
  repository's own row, keeping the model, effort and mode of the holder it replaces where the agent stays the same; a
  pick of who holds the role already is no change. The doctrine is read before `daoris.json` changes, which is exact because
  no choice touches the keys it reads (`paths`, `brief`, `drop`, `names`, `entries`).
- **What stops it**: a `daoris.json` Delivery cannot parse, a value that is not well formed (a stop in words, and nothing is
  computed from it), the doctrine refusing (an edited managed part), a casting change where `casting.json` cannot be read;
  and where the plan changes files (a plan of casting rows alone changes none), uncommitted work in the checkout, a line
  that does not exist, a main checkout on another branch, and a
  planned path the repository ignores (named, with the shallowest part of it git ignores; nothing is force-added).
- **What it warns of**, never a stop (the owner decides): a reader family that is the builder's (it never reads its builder's work), and a reader role cast to
  an agent of the builder's family (the holder path passes over no family, so that agent would read its own family's work), each a short title and a detail
  that says where the reader requirement goes when no family named can read: the reader role's holder, then the supervisor, then the owner. The builder's family
  is read by Setup and Delivery from the same casting: Setup reads the draft over the casting (the `cast/builder` choice, else the default builder `Units.Builder`), and a line builds with the agent the builder row covering its repository casts, else `Units.Builder`; a builder handed over to another agent is not seen until the makers of a run are wired (`Places.MakersOfRun`, the next slice), which checks the reader against every agent that built the run. The readers row and the reader role's row each name the other.
- **What the owner accepts**: one commit on the line, as whom it commits (the repository's own identity, else Daoris's: an item, never a stop), with its message (the first set-up's where the repository had no declaration, else what changes: *set
  the syntax gate*); the push where chosen; the doctrine's managed block
  and skills; the rows written to this machine's casting.

The changes, what stops it and what the owner accepts stand in sections of their own, under the row that applies the plan,
which counts the changes as their section does. Apply is offered only when something changes and nothing stops it.

## Apply

One held press (*Hold to apply*), bound to the plan it was shown: the Apply row's version moves with the plan's digest (the
line's tip, each file's text after, each casting row), and a press of another version refuses. One reading at a time: a
refresh never reads the checkout while Apply runs. Each step is done, refused with its reason, or skipped:
1. **Check**: the plan is read again; one whose digest differs from the plan shown (a new commit, an edited file, a draft
   that moved) refuses, and nothing is written.
2. **Declaration**: `daoris.json` as the plan showed it.
3. **Doctrine**: the doctrine command shipped with Daoris (`doctrine/` beside the host) runs `daoris apply` in the main
   checkout, a held process with a two-minute deadline, naming each file it writes.
4. **Commit**: the changed files must be exactly the planned ones, committed once on the line by the repository's own
   identity (`user.name` and `user.email` in its own config, never the machine's global one), else Daoris's neutral one (Copies' `CommitIdentity`, the one source for every commit Daoris makes); the commit is made through the library, so the
   repository's hooks do not run.
5. **Push**: only where chosen, through Copies.
6. **Casting**: the rows the plan shows, and only those, into the home's `casting.json` through Work, every other row kept; a
   home with no file first takes the fresh home's rows. Skipped when the commit was refused.

A refusal or a fault after the check (the doctrine failing, files the plan did not show, a locked file) puts back only what
Apply wrote, the files the plan and the doctrine name, as they were at the tip; any other file that changed meanwhile is the
owner's, left as it is and named under the step.

## Where it lives

- **Delivery** (`Setup`): the choices from `daoris.json` and the casting, the plan with its digest, Apply's steps; the
  doctrine is its port `IDoctrine`, the casting the kernel's `ICastSetup`.
- **Work**: `Casts` answers `ICastSetup`: a role's rows at a repository's place, its own and the wider one (`CastSeat`), and
  the rows a set-up writes, in one write. The host names a repository's place `machine/<name>`, so these rows are the ones
  Delivery and Lines find, and a line asks its supervisor at the place of its quest's repository.
- **Doctrine**: `daoris apply --plan`, and `daoris apply` naming what it writes.
- **Host** (`SetupRows`, kind `setup`): the drafts and the presses `set`, `clear` and `apply`, a thin projection of the plan
  into rows and words, and `DoctrineCommand`, the held run of the shipped command.
- **Views**: the place's sections, *Choices*, *The plan*, *What stops it*, *What you accept* and *What Apply did*, a plan's
  row placed by its `Class` (`change` and `warn` in the plan, `stop`, `accept`). A casting row says its role and place by their one wording.
- **Page**: the Studio's board draws the place; the `setting` organism over the `setting-row` molecule; the `passage`
  molecule (a `well` under its caption) for `Shape.Well`; `Shape.Item` as a line with no state mark whose title wraps whole
  (a warning or a stop is read in full) and whose first act is primary. `FormSpec.Initial` carries what a setting holds now, and a form of no lines is its pick alone.

## Left out

Several repositories in one plan, workspaces, adoption quests, and a draft kept across a
restart.