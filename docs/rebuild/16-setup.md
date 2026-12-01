# Wave 4b: setting a repository up (window slice 12)

The owner adds a repository in the Studio and makes it ready for work without editing a file by hand: the choices, then
the plan, then Apply, each step with its outcome, and each setting shown on the thing it is about (the repository's page).
The behaviour and the words come from the earlier window's set-up (choices, then a review, then Apply with each step's
outcome; a value's source with its *Clear*). Its weight stays behind: workspaces, driving, adoption quests, presets,
receipts and acceptances by blob.

## The choices

The repository's Studio page (`repository/<name>`, a place of the Studio's) holds one setting row per value. Each row says
what the value is and where it comes from: the repository's `daoris.json`, the machine's casting, Daoris's default, or the
owner's choice that Apply will write. A value that is not the default carries *Clear*, which sets it back to the default.
- **How work lands**: the line (`delivery.line`, default `main`) and whether to push it (`delivery.push`, default no).
- **The checks**: the gates (`gates`, one `name: command` a line; none by default).
- **Who reads the changes**: the reader families (`delivery.readers.families`; none by default).
- **Generated paths**: `delivery.generated`, one glob a line.
- **Daoris's doctrine**: whether to run `daoris apply`. It defaults to yes where the repository holds a `daoris.lock`.
- **Who drives**: the builder, the reader and the supervisor at the repository's place (`machine/<name>` in `casting.json`),
  each an agent and an account of those that exist (*any account* of an agent is one choice). A role with no row is
  vacant. A row from a wider place is shown as the machine's, and *Clear* removes only the repository's own row.

The choices are a draft the host holds in memory until Apply; nothing is written while they change.

## The plan

Computed in C# on every change of the draft, and nothing is written:
- **The changes, per file.** `daoris.json` before and after, in full. The file is written only where a value differs, and
  it is rewritten indented with every key it had kept. Then the doctrine's files, from `daoris apply --plan`, which names
  each file it would write or remove and writes nothing. The plan reads the doctrine before `daoris.json` changes, because
  no choice here touches the keys the doctrine reads (`paths`, `brief`, `drop`, `names`, `entries`). Then the casting rows,
  before and after.
- **What stops it**: a checkout with uncommitted work, a `daoris.json` Delivery cannot parse, a line that does not exist,
  a main checkout on another branch, a value that is not well formed, the doctrine refusing (an edited managed part).
- **What the owner accepts**: one commit on the line in the main checkout, with its message; the push where chosen; the
  doctrine's managed block and skills, which `daoris check managed` then holds; the rows written to this machine's casting.

Apply is offered only when something changes and nothing stops it.

## Apply

One held press. The steps run in order, each done, refused with its reason, or skipped:
1. **Check**: the plan is computed again, and a plan that differs from the one shown (a new commit, an edited file) refuses.
2. **Declaration**: `daoris.json` is written as the plan showed.
3. **Doctrine**: the doctrine command shipped with Daoris (`doctrine/` beside the host) runs `daoris apply` in the main
   checkout as a held process with a two-minute deadline.
4. **Commit**: the changed files must be exactly the planned ones. They are committed once on the line with the message
   shown. Anything else refuses, and the files are put back as they were at the commit.
5. **Push**: only where the choice says so, through Copies' push.
6. **Casting**: the rows are written to the home's `casting.json`, keeping every other row. A home with no file first takes
   the fresh home's defaults, so nothing it relied on is lost. This step is skipped when the commit was refused.

## Where it lives

- **Delivery** (`Setup.cs`): the choices read from `daoris.json`, the repository's plan, and Apply's repository steps. It owns
  the declaration, the line and the push. The doctrine is a port (`IDoctrine`) the host answers.
- **Work**: the casting rows at a place, read and written (`CastAt`, `Cast`). The host now names a repository's place
  `machine/<name>`, so the rows the set-up writes are the ones Delivery and Lines find.
- **Doctrine**: `daoris apply --plan`.
- **Host** (`SetupRows`, kind `setup`): the drafts, the rows and their words, the press verbs `set`, `clear` and `apply`, and
  the held run of the shipped doctrine command.
- **Views**: the `repository/<name>` place, with three sections (*Choices*, *The plan*, *What Apply did*). The Studio's
  repository lines open it.
- **Page**: the `board` template, `setting-row` (label, source, control), and `well` (`Shape.Well`: text as written, mono).
  `FormSpec.Value` carries what a setting holds now.

## Left out

Workspaces and several repositories in one plan; adoption quests; the risk policy (slice 9); a plan kept across a restart
(the draft is gone, and nothing was written).
