# Wave 4b: setting a repository up (window slice 12)

The owner adds a repository in the Studio and makes it ready for work without editing a file by hand: the choices, the
plan, then Apply, each step with its outcome, each setting on the thing it is about. The behaviour and the words come from
the earlier window's set-up (choices, a review, Apply with each step's outcome, a value's source with its *Clear*); its
weight stays behind (workspaces, driving, adoption quests, presets, receipts, acceptances by blob).

## The choices

A repository's line in the Studio opens its set-up (`repository/<name>`, a place of the Studio's), one setting row per value:
- **How work lands**: the line (`delivery.line`, default `main`) and whether to push it (`delivery.push`, default no).
- **The checks**: `gates`, one `name: command` a line; none by default.
- **Who reads the changes**: `delivery.readers.families`, by commas; none by default.
- **Generated paths**: `delivery.generated`, one glob a line.
- **Daoris's doctrine**: whether to run `daoris apply`; yes where the repository holds a `daoris.lock`.
- **Who drives**: the builder, the reader and the supervisor at `machine/<name>` in `casting.json`, each an agent with *any
  account* or one of its accounts that exist. A role no row covers is vacant.

Each row says where its value comes from: the repository, the machine's casting (for this repository, or at a wider place),
Daoris's default, or the owner's choice that Apply writes. *Clear* sets the default back; on a casting row it removes the
repository's own row. The choices are a draft the host holds until Apply.

## The plan

Computed in C# on each change of the draft; nothing is written.
- **The changes, per file**: `daoris.json` before and after, in full, written only where a value differs, indented, every
  other key kept; the doctrine's files, from `daoris apply --plan`; the casting rows, before and after. The doctrine is read
  before `daoris.json` changes, which is exact because no choice touches the keys it reads (`paths`, `brief`, `drop`,
  `names`, `entries`).
- **What stops it**: a `daoris.json` Delivery cannot parse, a value that is not well formed (a stop in words, and nothing is
  computed from it), the doctrine refusing (an edited managed part); and where the plan changes files, uncommitted work in
  the checkout, a line that does not exist, a main checkout on another branch, a repository that names no git identity to
  commit as, and a planned path the repository ignores (named, with the shallowest part of it git ignores; nothing is
  force-added).
- **What the owner accepts**: one commit on the line with its message; the push where chosen; the doctrine's managed block
  and skills; the rows written to this machine's casting.

Apply is offered only when something changes and nothing stops it.

## Apply

One held press. Each step is done, refused with its reason, or skipped:
1. **Check**: the plan is read again; one that differs from the plan shown (a new commit, an edited file) refuses.
2. **Declaration**: `daoris.json` as the plan showed it.
3. **Doctrine**: the doctrine command shipped with Daoris (`doctrine/` beside the host) runs `daoris apply` in the main
   checkout, a held process with a two-minute deadline, naming each file it writes.
4. **Commit**: the changed files must be exactly the planned ones, committed once on the line as the repository's own git
   identity (`user.name` and `user.email` as git reads them there); the commit is made through the library, so the
   repository's hooks do not run.

A refusal or a fault after the check (the doctrine failing, files the plan did not show, a locked file) puts back only what
Apply wrote, the files the plan and the doctrine name, as they were at the tip; any other file that changed meanwhile is the
owner's, left as it is and named under the step.
5. **Push**: only where chosen, through Copies.
6. **Casting**: the rows into the home's `casting.json`, every other row kept; a home with no file first takes the fresh
   home's rows. Skipped when the commit was refused.

## Where it lives

- **Delivery** (`Setup`): the choices from `daoris.json`, the plan, Apply's repository steps; the doctrine is its port
  `IDoctrine`.
- **Work**: a role's row at a place, read (`Seat`) and written (`Cast`). The host names a repository's place
  `machine/<name>`, so these rows are the ones Delivery and Lines find.
- **Doctrine**: `daoris apply --plan`.
- **Host** (`SetupRows`, kind `setup`): the drafts, the rows and their words, the presses `set`, `clear` and `apply`, and
  `DoctrineCommand`, the held run of the shipped command.
- **Views**: the place's sections, *Choices*, *The plan* and *What Apply did*.
- **Page**: the Studio's board draws the place; the `setting` organism over the `setting-row` molecule; the `well` molecule
  for `Shape.Well`. `FormSpec.Value` carries what a setting holds now, and a form of no lines is its pick alone.

## Left out

Several repositories in one plan, workspaces, adoption quests, the risk policy (slice 9), and a draft kept across a
restart.
