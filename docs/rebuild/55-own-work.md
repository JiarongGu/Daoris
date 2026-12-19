# 55. The first run of this repository's own work through the console, which did not land

This is the first run of `ROADMAP.md`'s step [S3](../../ROADMAP.md#s3-daoris-carries-one-piece-of-its-own-work):
one small piece of this repository's own work, started at the [console seat](51-surface.md#3-console) and built,
checked and read through Work and Delivery under this repository's own declaration. It follows the scratch runs of
[note 52](52-real-run.md) and uses the same relay and send helpers. A stand-in for the person drove the console and
counted every line it sent. The piece passed both of Daoris's readings on its second task, both on the builder's own
maker, but it did not land, and a reading by another maker taken afterwards failed it. S3 is not done.

## Set-up

- Host 1 ran build `4231c64` (main, carrying the seat stamp of [note 53](53-press-seat.md)). Host 2 ran build `0ece9b1`
  (main, carrying [D41](../decisions/D41.md)'s fix). Each time the Host's Debug output was copied to a fresh folder under
  `_fixtures/` and started as `daoris-host serve --seat console`, with `DAORIS_HOME` a fresh home there and
  `DOTNET_ENVIRONMENT=Production`. Host 2 reopened the same home. The record version was 30 both times.
- One Claude account, `ultra`, with note 52's dedicated sign-in home (an Ultra plan) and the same tool path. The default
  Claude config was never used. It read Signed in, Ready.
- This repository was registered by hand, once. The repository scope `settings/repositories/daoris.json` held
  [`repository-settings.json`](../repository-settings.json)'s roles, `repositoryFolder` (the main checkout) and the
  account pin `ultra` on both roles, as the [router](../README.md) says. The builder was cast
  `claude . sonnet . medium` and the reader `claude . sonnet . high`. Every session answered as `claude-sonnet-5-5`.
- This repository's own [`daoris.json`](../../daoris.json) declared the checks `checks` (`node tools/rebuild-checks.ts`)
  and `reader` (role `reader`, readings wide and close). `copies.carry` held the private-name list and `copies.setup`
  ran `node tools/worktree-setup.mjs`. `delivery.land` was `node tools/land.ts` with `autoLand` false, and `tries` was
  the default 3.
- The piece was S3's own: every later session on a task is given the task's notes. Request 1 (task 308), in the person's
  words, said that a session that picks a task up after the first one gets only the checkout and the first brief, unless
  the task is in a fix or a note is a redirection. It pointed to `StartBrief` in
  [`Dispatch.cs`](../../src/Daoris.Work/Dispatch.cs). It asked that any start after the first carry the notes written
  so far, each with its author, oldest first, within a bound on their total size. The first start stays as it is. The
  tests come first.
- Both readings were on the builder's own maker. **They are a fall-back:** no other family was configured. The record
  reads `fallback false` on the wide reading and `fallback true` on the close one, since
  [note 49](49-layer-5.md#role-requirements-slice-9-built) avoids only the previous reader's family.

## Result

1. The account was written and inspected (Signed in, Ready, 13 models). The repository registration through the console
   was refused: `repositoryFolder is read only in Settings`. The stand-in wrote the file by hand into the home's settings
   folder. The watch put it in force at once.
2. `requirements` read head `4231c64` with `checks` and the two readings. Task 308 was opened. `claim` answered
   `pressTimeout` (retryable) while Copies set the copy up.
3. **The copy's set-up failed**: `worktree-setup: restore failed (exit 1)`. Work retried it with a new copy each time and
   no limit, until the stand-in paused the task. The note kept only the program's standard error (npm's warnings), not
   `dotnet restore`'s error. Outside the product, with only `SystemRoot` and `PATH`, NuGet failed
   `Value cannot be null. (Parameter 'path1')`. Hal offered only `SystemRoot`, and the host handed each service only its
   `PATH`.
4. **This was fixed during the run, outside the product.** Branch `fix/service-environment` was built by a builder
   started outside Daoris and read by a Claude reader and a DeepSeek reader. Both failed it first, because Daoris's own
   Git would have read the person's global Git configuration. The fix keeps `PATH` alone for Copies' and Map's own Git.
   The land tool landed it as `0ece9b1` (D41). The stand-in quit host 1, started host 2 on that build and resumed the
   task.
5. An agent's session starts with only the account's `env` and `SystemRoot`, so the builder's own `dotnet test` would
   have failed the same way. Before resuming, the stand-in added the five profile folders and `ProgramFiles` to the
   account's `env`, which is the person's setting.
6. On resume, Work staffed builder session 5274 by itself. It wrote the tests first (`7c10903`), then the change
   (`84d2a10`), ran the checks (green, 81 s), committed and called `hand_back`.
7. Delivery's checks passed. The wide reading (session 5883) and the close one (6253) both gave **fix**, with the same
   must. The change was made inside `StartBrief`, which split, the dependency analysis at landing and the views also
   call. So the notes leaked into split children's briefs and into what a landing checks, and note 49 was not updated.
8. Work staffed a fix builder (6463) by itself, and its start carried the findings. Attempt 2 (`6aad309`) passed the
   checks. Wide (7180) and close (7600) gave **fix**: the start's own dependency analysis now read the notes.
9. Fix builder 7803 made attempt 3 (`6c7f7cb`), which passed the checks. Wide (8365) and close (8776) gave **fix**: the
   bound could drop the person's redirections silently, where before every redirection reached every start unbounded.
10. After the third try **the task read abandoned**. Its work stayed on its branch `daoris/308-5190`. Each round fixed
    the last must and the readers found a new one. The round did not converge in the three tries the declaration allows.
11. The stand-in opened task 9055 (request 2). It named that branch and settled the shape the three rounds circled.
    `StartBrief` stays unchanged and is the only text that splits, analysis and views read. A later start sends
    `StartBrief` whole, so no redirection or fix finding is dropped. Then it sends the other notes, newest first within
    the bound and oldest first in the text, with one line counting what was left out. The other notes are those that are
    not redirections, not carried by `StartBrief`, not blank and not Work's own staffing and retry notes. An over-long
    note is cut at a safe point with a mark. The request also asked for one renderer, named tests, and the sentences in
    note 49, `Board.cs` and `Doors.json`.
12. Builder 9140 cherry-picked the five commits, added a test commit and a fix commit (`4cd76d0`), ran the checks and
    handed back. The checks passed, and wide (9797) and close (10152) gave **pass**, each with shoulds only. The shoulds
    were a test that cannot fail, the surrogate branch untested, a test with no assertion of its own, and a note 49
    sentence that speaks of a fix at the first start, though a fix is never a first start. The task read ready to land
    about nine minutes after request 2 was opened.
13. The stand-in pressed `land`. The press answered `tasks.done.land`, nothing ran, and the task read ready to land
    again. This was by design then ([note 49](49-layer-5.md#land-after-all-pass)): with `autoLand` false, Delivery returned to
    ready with the hold `disabled` (`src/Daoris.Delivery/Land.cs`), and a person had to change `autoLand` to true. The
    desktop showed that hold on a task ready to land, but the console's row printed none and still offered `land`.
    Since 2026-12-19 (branch `code/land-on-press`) a person's press lands with `autoLand` false, and the console's row
    names the hold.
14. Quit. **The piece did not land.**

## Step-ins

All 50 lines came through the console seat from the stand-in. The record stamps the console's words "Console", and the
pause and resume notes read so. Nothing came through the desktop seat, and no agent pressed.

- **11 changed something or checked it**: the account write, the account inspect (a check, not a change), the task 308
  open and claim, the pause, quit
  (host 1), the account's `env` write, the resume, the task 9055 open and claim, and quit (host 2).
- **1 was accepted and did nothing**: `land`, held by `autoLand` false.
- **4 were refused**: the repository registration (`repositoryFolder` is read only in Settings), `evidence` with a task
  as its place (`console.invalid`), and two pauses sent with the row's `version` instead of the task's revision
  (`tasks.changed`).
- **34 were reads**: status, settings reads for a hash or revision, the preview, requirements, and 25 looks at the home,
  a session or a reading to see what Daoris was doing. The stand-in polled; `watch home` exists and was not used.
- **Done by hand outside the console**: the repository's settings file, the set-up failure reproduced, a fix branch built,
  read and landed outside the product, and the passing readings read from the sessions' evidence, since a passing reading
  leaves no note on the task.

Had nothing below been missing, the run would have needed seven steps: the account, the inspect, the registration, the
open, the claim, the land and the quit. Two of those seven failed. The registration was refused and done by hand, and
the land was accepted and did nothing. Beyond the seven, nine presses were needed, by cause:

| Cause | Presses beyond the minimum |
|---|---|
| Services' programs got no user profile (fixed, D41) | pause, quit, resume (3), and a branch outside the product |
| An agent's session starts with only the account's `env` | the account `env` write (1) |
| The review round did not converge in three tries | a second open and claim (2) |
| The row's `version` is not the task's revision | 2 refused pauses |
| A task is no evidence place | 1 refused read |

## Differed: the next build list

What the product could not do:

1. **Register a repository from Settings or the console.** `repositoryFolder` is read only there, so it was done by hand.
2. **Run a repository's declared programs with the user's profile.** Copy set-up, checks and the land command got only
   `SystemRoot` and `PATH`. Fixed in this run ([D41](../decisions/D41.md)).
3. **Start an agent with what its tools need.** A session gets only the account's `env`, and `dotnet` needs the profile
   folders. This was worked around in the person's setting. Whether a role starts from the person's environment is
   [S5](../../ROADMAP.md#s5-what-a-role-starts-from-and-the-reviewers-ground)'s question.
4. **Answer `claim` within the press's time when the copy's set-up is slow.** It answered `pressTimeout`, though staffing
   went on.
5. **Say why a set-up failed, and stop retrying it.** The note kept standard error only. Work retried a failing set-up
   with a fresh copy each time and no limit, until paused.
6. **Show a task's history as evidence.** `evidence` refuses a task as its place.
7. **Take one version for a steer.** The row's `version` and the task's revision differ, and the console takes the
   second.
8. **Converge a review round, or carry an abandoned task's work on.** There were three tries, each with a new must. When
   the task was abandoned its work stayed on a branch, and going on needed a new task whose words named the branch and
   settled the design. Nothing offers "continue this task", and nothing offers a design step when a round will not
   converge, though `ROADMAP.md`'s rule for fixes says such a round becomes one small design.
9. **Keep a passing reading's text on the task.** Only a fix verdict writes a note.
10. **Prove the checks itself.** Delivery's `checks` on `4cd76d0` printed "reused the receipt made … on
    daoris/9055-9058 / green in 0.0s". The builder's session had written the receipt for that tree, and the proof took
    it, so a builder's own run counts as the proof's.
11. **Mark a same-maker reading.** The wide reading reads `fallback false` and the close one `fallback true`, both on the
    builder's maker. Note 52's difference 3 is half open.
12. **Land on the stand-in's press while `autoLand` is false, or say why not at the console.** Delivery returns to
    ready with the hold `disabled`. The desktop shows it, but the console's row shows no hold and still offers `land`,
    and the press answers done. Done on 2026-12-19 by `code/land-on-press`: Delivery lands on a person's press, and the
    console's row names the hold.
13. **Hold an agent to its role's standing text.** The builder of task 9055 edited note 49 with a `node -e` script,
    though its instructions say to use its file tools. Instructions are text, and nothing holds them, as D39 means.
14. **Let a reader run anything.** Every reader said it could not run tests, the build or git in the read-only proof,
    and relied on the checks' line. As in note 52, no reader ran the tests, the build or git in the proof.

## Matched the notes

- The seat stamp ([note 53](53-press-seat.md)): the pause and resume notes read "Console".
- The repository scope, once on disk, was in force at once. The preview named each value's file. The account's `env`
  write was in force at once.
- A host restart on a build of the same record version reopened the home with the task paused, and resume staffed it.
- Work staffed each fix builder itself after a fix verdict, and the fix start carried the findings
  ([note 49](49-layer-5.md#work)).
- The builders wrote the tests first and called `hand_back`. The stand-in did not tell them how to submit; Work's
  start text ends with its submission line, as in note 52.
- Delivery read both readings in separate sessions. The third failed try abandoned the task, as
  [note 49](49-layer-5.md#program-requirements-slice-8-built) says of the attempt limit.

## Left to run

- The piece is not on main. It waits on branch `daoris/9055-9058` at `4cd76d0`, seven commits on `0ece9b1`.
- The two same-maker readings in Daoris passed it. A reading by another maker (DeepSeek), taken outside the product
  after the run, failed it, so the piece is not ready to land as it stands. Its must: the test
  `A_fix_start_keeps_its_findings_whole_beyond_the_bound` passes without the change, since main already sends a fix's
  notes whole. Its shoulds: `A_later_start_says_how_many_older_notes_it_leaves_out` asserts no number, though two
  notes are left out; and note 49 and `Board.cs` say the next holder's start carries a release note, though that note
  is bounded like any other and can be left out. Its nits on `Doors.json`, note 49's door table and a comment in
  `Dispatch.cs` were left unchanged.
- It did not land through Delivery because this repository's committed declaration has `autoLand` false, and a person's
  `land` did not then override it. The run had assumed the stand-in's press would land it. Since 2026-12-19
  (`code/land-on-press`, note 49) a person's `land` press lands a ready task with `autoLand` false, so in the next run
  a press can land it once it is ready.
- S3 stays open. [D4](../decisions/D4.md)'s third point, that this repository is built outside the product's delivery,
  still holds. Nothing yet says that this repository's work goes through the product, since the first piece did not
  land through it.
