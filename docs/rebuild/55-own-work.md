# 55. This repository's own work through the console: three runs, the third landed, and S4's build, three runs, the third with a second maker inside Daoris

This note records the runs of `ROADMAP.md`'s step [S3](../../ROADMAP.md#s3-daoris-carries-one-piece-of-its-own-work):
one small piece of this repository's own work, started at the [console seat](51-surface.md#3-console) and built,
checked and read through Work and Delivery under this repository's own declaration. It follows the scratch runs of
[note 52](52-real-run.md) and uses the same relay and send helpers. A stand-in for the person drove the console and
counted every line it sent. In the first run the piece passed both of Daoris's readings on its second task, both on
the builder's own maker, but it did not land, and a reading by another maker taken afterwards failed it. The sections
from "Set-up" to "Matched the notes" are that run's. [The finish](#the-finish-2026-12-19-evening), the same evening,
brought the piece to ready to land twice; another maker's reading failed it both times, and the run stopped after
one fix round with no `land` press. In [the third round](#the-third-round-2026-12-20), the next night, Delivery
landed the piece on the stand-in's press after one fix round, and main was pushed. In
[S3's close](#s3s-close-2026-12-20), the same day, the steward's answers went in as three branches, with no run.
[S4's build](#s4s-build-2026-12-20) records three runs of S4's pieces, carried through Daoris, the first two read by another maker
outside it and the third with a second maker inside Daoris; five pieces are on main so far (1, 4, 5, 9 and 10).
[The build list placed](#the-build-list-placed) puts what the product could not do in each run against the next
steps. S3's one open proof, a reading that avoids the author's maker first, read by another maker inside Daoris, was
met in S4's third run, in the landing of `84443e6`.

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
  [note 49](49-layer-5.md#role-requirements-slice-9-built) then avoided only the previous reader's family (item 11,
  built in [S3's close](#s3s-close-2026-12-20)).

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

This count and the two after it were kept by hand from the console's lines. From [note 56](56-sustained-use.md#l-the-count-as-a-reading-piece-10)'s
piece 10 the presses that changed a task are read from Records by seat, verb and cause. The tables of causes here say
why a press was needed (a defect met), which the record does not hold; the record's causes say what the board showed.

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

1. **Register a repository from Settings or the console.** `repositoryFolder` was read only there, so it was done by hand.
   Done in S4's piece 4: Settings writes it, and `open` takes the folder and branch from the registration.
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
    it, so a builder's own run counts as the proof's. Done on 2026-12-20 by `chore/s3-small`: the declared checks pass
    `--recheck`.
11. **Mark a same-maker reading.** The wide reading reads `fallback false` and the close one `fallback true`, both on the
    builder's maker. Note 52's difference 3 is half open. Done on 2026-12-20 by `code/reading-makers`: with one maker
    both readings are marked fall-back.
12. **Land on the stand-in's press while `autoLand` is false, or say why not at the console.** Delivery returned to
    ready with the hold `disabled`. The desktop showed it, but the console's row showed no hold and still offered
    `land`, and the press answered done. Done on 2026-12-19 by `code/land-on-press`: Delivery lands on a person's press, and the
    console's row names the hold.
13. **Hold an agent to its role's standing text.** The builder of task 9055 edited note 49 with a `node -e` script,
    though its instructions say to use its file tools. Instructions are text, and nothing holds them, as D39 means.
14. **Let a reader run anything.** Every reader said it could not run tests, the build or git in the read-only proof,
    and relied on the checks' line. As in note 52, no reader ran the tests, the build or git in the proof.
15. **Return its copies when the host quits.** The copies stayed behind after the hosts quit and were removed by
    hand. S4's first run showed the cause: Delivery's check and reading copies were never returned, because the save
    refused a checkout holding ignored files at risk (the declared set-up's build output, which the comparison with the
    main checkout does not clear unless a file is byte-identical, small and plain) and each cleanup ended with "Ignored files outside the save" pending. After about an hour
    21 copies held 11.9 GB against the 10 GB budget, and every new copy was refused. Fixed in Copies: a consumer's
    copy is returned whole, ignored files included, and a task's copy no longer counts the ignored files the set-up
    made or what Copies carried in (record version 32; a home from an earlier build is purged, D2). Remaining case:
    a writer who builds in a task's copy and leaves ignored files beside the set-up's keeps that copy's return
    pending, as it should for files no one has judged, unless they are regenerable output (under node_modules, dist,
    build, out, target and the rest CheckoutFiles skips), or are not seen: a writer's file in a set-up folder past
    the 5000-file listing limit, and a writer's overwrite of a path that was brought (Copies matches a brought file
    by its path). A .NET writer's `bin` and `obj` are
    not in that set, so a `dotnet build` in a task's copy keeps it pending through the new `bin` and `obj` paths it
    makes (a rebuild that only overwrites paths the set-up already brought is not seen): a known gap.
16. **Read with another maker.** Both readings that passed `4cd76d0` were on the builder's own maker, and the reading
    by another maker, taken outside the product, failed it. Nothing in the product could have taken that reading,
    since no other family was configured. Code built on 2026-12-20 by `code/reading-makers`: a reading avoids the
    author's maker first; its proof waited on another maker inside Daoris, and came on 2026-12-20 through the console,
    in the landing of `84443e6` (S4's third run, step 3).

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

## The finish (2026-12-19, evening)

### Three branches first

The steward's answers to the first run went in as three branches before the second. Each was built by a builder
started outside Daoris, read by a Claude reader and a DeepSeek reader, given one fix pass and landed by the land tool.
The verdicts are the first readings'.

- `canon/subagents-rebase`: canon's subagents entry has a builder rebase on main before its hand-back, never merge,
  with the reason in general terms. Claude and DeepSeek: pass with fixes. Landed as `d207cb4`.
- `chore/d41-ceilings`: the ceilings of copies, delivery and plugins at D41's measured numbers. Claude: pass with
  fixes; DeepSeek: pass. Landed as `8322c17`.
- `code/land-on-press`: `autoLand` means only "land without a press", a person's `land` press lands a ready candidate
  with it false, and the console's row names a task's hold; note 49, `ROADMAP.md` and this note followed. Claude and
  DeepSeek: fail. Landed as `87168bc`.

### The run

The set-up was the first run's, with these differences. The host ran build `87168bc` (main, carrying land-on-press) in
a fresh home. The account text was the first run's, with the profile folders already in its `env` (item 3's
work-around). The repository was registered by hand again (item 1). The builder and reader casts were the same, and
every session answered as `claude-sonnet-5-5`. Times are UTC.

1. Request 3 (task 304) named branch `daoris/9055-9058` and the three findings the other maker's reading had made on
   `4cd76d0`. The test `A_fix_start_keeps_its_findings_whole_beyond_the_bound` passed without the change, since main
   already sent a fix's notes whole. `A_later_start_says_how_many_older_notes_it_leaves_out` asserted no number. Note
   49 and `Board.cs` said the next holder's start carries a release note, though that note is bounded like any other
   and can be left out.
2. Opened at 11:50:00 and claimed at 11:50:12; the claim answered in time. Builder 389 brought the seven commits over,
   added a test commit (`8f20494`) and a fix (`e99d8cd`), and handed back at 11:53:26.
3. Delivery's checks passed by reusing the builder's own receipt ("green in 0.0s"). Wide (998) and close (1330) gave
   **pass**, the wide reading `fallback false` and the close one `fallback true`. The task read ready to land at
   12:01:23, about eleven minutes after the open.
4. Another maker's reading of `e99d8cd` (DeepSeek), taken outside the product, gave **fail**. Its must: note 49's "so a
   note never widens the affected repositories" was false for redirections and fix findings, which the start brief
   carries into the analysis. Its should: the test that a note does not widen them had no mapped surface and could not
   fail. Its nits: the fix test failed in a helper before its own assertion, and the release note's bound was worded
   loosely.
5. The steward allowed one fix round. At 12:10:09 the stand-in sent `redirect` with those findings on the ready task.
   It answered done and the note was recorded, but **the task stayed ready to land with no holder and still offered
   `land`**: on a ready task a redirect then only recorded its note (since `code/redirect-ready` it sends the task
   back to a builder, item 17). At 12:10:31 `claim` sent it back. Builder 1605's start
   carried request 3 whole, then the redirection. It handed back `f7462da` at 12:13:12, one commit holding tests and
   documents, with no tests-first commit.
6. The checks reused the builder's receipt again. Wide (2221) gave pass. Close 2628 was a broken launch; Delivery ran it
   again, and close 2902 gave **fix**: note 49 said "at the first start … for a fix", though a fix is never a first
   start. Work staffed fix builder 3094 by itself. It made `4aedd8f`, a tests-first commit whose test passes before and
   after its change, and `51a5cfd`.
7. On `51a5cfd` the checks ran for real (87 s), because the builder had run them before committing and left no receipt
   for that tree. Wide 3667 and 3949 and close 4668 were broken launches, each run again; wide 4227 and close 4972 gave
   **pass**. The task read ready to land again at 12:27:25.
8. Another maker's reading of `51a5cfd` gave **fail**. Its must: note 49's "every start after it … sends the start
   brief whole, so no redirection and no finding is dropped or cut" is false for Delivery's findings outside a fix, the
   `blocked` and `stale` notes. The next staffing resets the task's delivery state (`Board.cs`), so the start brief
   leaves them out and the bound can drop or cut them. Its should: "one note over the bound is cut", where only the
   newest is. Its nits: the release note's cut cannot be reached, and the cut's surrogate branch is untested. It found
   the rest sound, including that each named test now fails on main for its own reason.
9. **No `land` press.** The steward's rule allowed one fix round, and the run stopped. At 12:46:56 the board was
   written out as text; at 12:47:09 `quit` answered and the host exited 0. Fourteen copies were left as locked
   worktrees after the quit and removed by hand.

### The count

All 14 lines came through the console seat from the stand-in. Nothing came through the desktop seat, and no agent
pressed.

- **6 changed something or checked it**: the account write, the account inspect (a check, not a change), the open,
  the claim, the second claim and the quit.
- **1 was accepted and did not do its purpose**: the redirect on the ready task.
- **0 were refused.**
- **7 were reads**: status, a settings read, open settings, the preview, requirements, one `watch home`, and the last
  `open home`. The one watch replaced the first run's 25 looks.
- **Done by hand outside the console**: the repository's settings file, and the builders' transcripts read after the
  quit, since the watch carries only a session's latest words.

Of the minimum's seven steps (the account, the inspect, the registration, the open, the claim, the land and the
quit), six were made, the registration by hand again; the land was not pressed, by the steward's rule. Beyond the
minimum, by cause:

| Cause | Lines beyond the minimum |
|---|---|
| The other maker's reading is outside the product; it failed `e99d8cd`, and the steward sent one fix round | the redirect (1) |
| A redirect on a ready task recorded its note and staffed no builder | the second claim (1) |
| The board written out as text before the home is removed | the last `open home` (1) |
| Seeing the work | status, settings read, open settings, preview, requirements and the watch (6 reads) |

Work and Delivery did the rest by themselves: three builders (389, 1605 and 3094), one fix round Delivery sent itself,
ten reader launches of which four broke and were run again, and two arrivals at ready to land.

## The third round (2026-12-20)

### Two branches first

The steward's three answers to the finish went in as two branches before the third round. Each was built by a builder
started outside Daoris, read by a Claude reader and a DeepSeek reader, given one fix pass and landed by the land tool
with `--push`. The verdicts are the first readings'.

- `chore/build-servers-land-push`: the builder role and the branch-worker agent build and test with
  `--disable-build-servers` and never stop the machine's build servers, and `rebuild-checks.ts` and
  `worktree-setup.mjs` pass the option too (item 19). This repository's `delivery.land` became
  `node tools/land.ts --push`, and the land tool takes one `--push` anywhere, in either form. Claude and DeepSeek:
  fail, both on two false sentences (one in note 00, and this note's item 19 still quoting the old role text), fixed
  in the one pass. The answer not to pass `--recheck` was kept. Landed as `5af0d5b`.
- `code/redirect-ready`: a redirect on a task its last writer left unheld (released or stopped, ready to land or with
  the person; not paused, not settling) sends it back to work with the words. A task with a holder still has the
  words sent at once to the holder and each live helper, and every other task keeps them for its next start (item
  17). Claude and DeepSeek: pass with fixes. Landed as `8e3d772`.

### The run

The set-up was the finish's, with these differences. The host ran build `8e3d772` (main, carrying both branches) in a
fresh home, with the earlier runs' account text. The repository was registered by hand again (item 1). The builder
was cast `claude . sonnet . medium`, and every session answered as `claude-sonnet-5-5`. Times are UTC, where it was
still 2026-12-19.

1. Request 4 named branch `daoris/304-307` at `51a5cfd` and the findings the other maker's reading had made on it
   (item 8 of the finish's run: its must, its should and its nits).
2. Opened at 14:12:29 as task 304, with claim 307: a fresh home restarts the record's numbers, and the same presses in
   the same order gave the finish's numbers again. The claim answered `pressTimeout` (retryable) while staffing went
   on. **Every copy set-up failed**: Git refused to create `refs/heads/daoris/304-307`, since that branch already
   existed. It was the finish's kept branch, the very one the request named. Work retried with a new copy each time and
   no limit, about 90 notes in 30 seconds. The first pause was refused (`tasks.changed`: the retries moved the revision
   several times a second); the second held it at 14:13:31. At 14:21:30 the stand-in stopped task 304, which stayed
   ready (item 22), and checked the branch list by hand.
3. Opened again at 14:22:02 as task 3287; the claim at 14:22:17 answered in time, and builder 3372 took copy
   `daoris/3287-3290`. It cherry-picked task 304's twelve commits and added `8d51a69` (a test that the cut never splits
   a surrogate pair), `0febc4d` (documents) and `1bd1ba1` (the two bound tests follow `code/redirect-ready`).
4. Delivery's checks passed by reusing the builder's receipt ("green in 0.0s"). Wide 4084 was a broken launch, run
   again as 4364: **pass**, `fallback false`. Close 4789: **pass**, `fallback true`. The task read ready to land at
   14:35:36, about thirteen minutes after the open.
5. Another maker's reading of `1bd1ba1` (DeepSeek), taken outside the product, gave **fail**. Its must: this note's new
   record said the finish's land command already pushed, though `--push` came later (`89101b2`). Its shoulds were three
   sentences of note 49 on what a later start carries of Delivery's findings and on a retried start. Its nits: a phrase
   of this note, an older over-long note no test pinned, and no changelog entry.
6. The steward allowed two fix rounds. At 15:07:49 the stand-in sent `redirect` with those findings on the ready task.
   **Work staffed builder 5118 at once, with no claim, and `land` was no longer offered** (item 17, met in real use).
   It added `319c339` (the test of the older over-long note) and `90f46dd` (documents and the changelog entry). The
   checks reused its receipt; wide 5576 gave **pass** (`fallback false`) and close 5996 **pass** (`fallback true`),
   with no broken launch. The task read ready to land at 15:16:08.
7. Another maker's reading of `90f46dd` gave **pass with fixes**: one nit, that the changelog entry said a fix start
   carries its findings whole where it carries every note without an action whole. It confirmed the rest, including
   that each named test fails without its change.
8. At 15:27:26 the stand-in pressed `land`, with `autoLand` false. The checks reused the builder's receipt of 15:10:25,
   and the readings were kept, with no new session. **The piece landed at 15:28:50**: main `90f46dd`, proved by
   ancestry, with the declared `node tools/land.ts --push`, which moved the remote's main to `90f46dd`, a fast-forward
   of seventeen commits on `8e3d772` (item 12, met). The board was written out at 15:29:07, and `quit` at 15:29:13
   exited 0.
9. Ten copies were left as locked worktrees after the quit and removed by hand. Branch `daoris/3287-3290` was deleted
   after the land, its work merged. `daoris/304-307`, `daoris/308-5190` and `daoris/9055-9058` were kept; their work
   is on main.

### The count

All 19 lines came through the console seat from the stand-in. Nothing came through the desktop seat, and no agent
pressed.

- **11 changed something or checked it**: the account write, the account inspect (a check, not a change), the open
  and claim of task 304 (the claim answered `pressTimeout`, retryable, while staffing went on into the retries, as in
  the first run), the pause that held, the stop, the open of task 3287, its claim, the redirect, the land and the quit.
- **0 were accepted and did nothing.**
- **1 was refused**: the first pause (`tasks.changed`).
- **7 were reads**: status, a settings read, open settings, the preview, requirements, one `watch home` for the whole
  run, and the last `open home`.
- **Done by hand outside the console**: the repository's settings file, the branch list checked before the second
  open, and the worktree list after the quit, with the copies' removal.

Of the minimum's seven steps (the account, the inspect, the registration, the open, the claim, the land and the
quit), all seven were made, the registration by hand again. Beyond the minimum, by cause:

| Cause | Lines beyond the minimum |
|---|---|
| The copy's branch name collided with a branch an earlier home left, and Work retried the set-up without limit | task 304's claim, two pauses, the stop and the second open (5) |
| The other maker's reading is outside the product; it failed `1bd1ba1` | the redirect (1) |
| The board written out as text before the home is removed | the last `open home` (1) |
| Seeing the work | status, settings read, open settings, preview, requirements and the watch (6 reads) |

Work and Delivery did the rest by themselves: two builders (3372 and 5118, the second staffed by the redirect with no
claim), five reader launches of which one broke and was run again, two arrivals at ready to land, and the land and
its push on the person's press.

## S3's close (2026-12-20)

### Three branches

The steward answered the third round's report: build item 11; build item 16's code now and prove it in tests with
two makers in the stub, its real proof waiting for a second maker's account inside Daoris
([the dated list](../../ROADMAP.md#the-dated-list), from 2026-12-20); build item 21, then remove a kept `daoris/`
branch only where `git cherry main <branch>` shows every commit on main; and the small things as one branch.
`AGENTS.md`'s landing line then stayed, since Delivery runs the same land tool; it now says that Delivery lands a ready
task on its press and the tool by hand is a step-in. The answers went in as three branches. Each was built by
a builder started outside Daoris, read by a Claude reader and a DeepSeek reader, given one fix pass and landed by the
land tool with `--push`. The verdicts are the first readings'.

- `code/copy-branch` (item 21): a writer's copy takes the first branch name no branch holds, `daoris/{task}-{claim}`,
  else `.2`, `.3` and so on; a name is taken when that branch or any branch under it exists. Git still only creates,
  so a branch made between the check and the creation fails that take with nothing touched, and the next take picks
  the next name. Claude and DeepSeek: pass with fixes. Fixed: branches under the name, tests pinning `.2` and `.3`, and
  the race test. Landed as `57cf017`.
- `chore/s3-small`: this repository's declared `checks` pass `--recheck`, so Delivery's proof runs the checks itself
  (item 10). Note 49 says when the land reuses the proof's receipt, when the builder's, and when it reruns.
  `ROADMAP.md`'s rule for fixes says a confirmed false sentence or a fault met in real use is fixed. Canon's
  `file-tools` entry says to wait for the approval a command asks for. Note 46 was already true (fixed on 2026-12-19
  by `d3e9e72` and `f42e556`), and the S2a leftover findings named nothing in tracked files. Claude and DeepSeek: pass
  with fixes. Fixed: note 49's receipt conditions, and a tools test that a detached proof's `--recheck` replaces the
  builder's receipt and the land reuses it. Landed as `cd8179a`.
- `code/reading-makers` (items 11 and 16): a reading avoids the author's maker first, then the earlier reader's. With
  one maker both readings run there and both are marked fall-back. With the author's maker and one other ready, both
  readings go to the other, and the close one, on the wide reader's maker, is marked fall-back. The record's version
  is 31. Claude and DeepSeek: fail, both on sentences the change made false: `docs/model-roles.md` and
  `daoris.json`'s reason still said "different makers where two are ready", and the decision that a reading reports
  its maker's family still stated the rejected rule. Fixed: those three, the decision with a dated note; a reading
  beside an avoided session whose maker cannot be named is marked a fall-back, the reader's choice being one function
  (`RuntimeService.PickAsync`) with its tests; a test that a reading is never reused for another author's submission,
  since the avoid list is in its input, and note 49 says so; `ROADMAP.md`'s two lines on marking a same-maker review by
  hand, now only for reviews taken outside the product; note 52's two passages in the past tense; note 41's tie rule,
  the first in cast order, with a test; and the fall-back words in the window, which no longer name an earlier reader.
  Landed as `1426b48`.

### Branches removed

The first run's `daoris/308-5190` and `daoris/9055-9058` were removed: `git cherry main` marks every commit of each
`-`. The finish's `daoris/304-307` was kept then: `git cherry` marks `e99d8cd` and `51a5cfd` `+`, since their content
reached main as the conflict-resolved cherry-picks `fa31c48` and `9115436`, which it does not match. Its removal was
the steward's to decide; it was deleted on 2026-12-20 (see [Left to run](#left-to-run)).

### No run

No run went through Daoris this round. Items 11 and 21 were not yet proved in real use then. Item 11 was proved in
S4's second run, and item 21 is proved by whichever later run first shows it ([Left to run](#left-to-run)).

## S4's build (2026-12-20)

S4's ten pieces ([note 56](56-sustained-use.md#b-the-pieces-in-order)) are each a root task opened at the console, so
the build is itself a run of Daoris on this repository. Three runs have been made so far, and the build is not finished;
the third had a second maker inside Daoris. In all three, a stand-in for the person (Claude Opus 5.5, Anthropic)
carried the work through Daoris at the console seat. In the first two it was on one maker inside Daoris (the account
`ultra`, every session `claude-sonnet-5-5`), and a reader of another maker (DeepSeek, `deepseek-flash`), started by the
launcher outside the product in a room of tracked files only, read each final commit. Those readings are outside the
product, as in the earlier runs (item 16). In the third a Codex account was inside Daoris beside `ultra` (see
[the third run](#the-third-run)). The runs' own logs are not in
the repository; what follows is what the stand-in counted and what the home's record shows.

### The first run

#### The run

Main `df395dd` to `49f0f42`. Four hosts ran on one fresh home, the record's version 31.

1. Landed by Delivery on the stand-in's `land` press: `b634fb8` (a fix met in the run: Delivery's landing reverted a
   generated file only the task changed, item 24), `29d361c` (piece 1, note 56 and ROADMAP's S4) and `49f0f42`
   (piece 9, unknown lines and tools).
2. Stopped at the round limit, each after the other maker failed it a third time: the Copies fix (task 13423,
   `d41fe11`), piece 2 (task 4589, `ec8431f`) and piece 4 (task 36011, `7a03c1b`).
3. Abandoned by Delivery at its review limit: piece 5 (task 46307). Its brief contradicted [D39](../decisions/D39.md)
   (a live layer of starter roles); Daoris's own readings caught it, and the third review round's builder rewrote D39.
4. Not opened: pieces 3, 6, 7, 8 and 10.
5. Item 21 was **not proved**. Before its first open the run made `daoris/304-307` at main, as the plan was, but the
   first open took task 309 and its claim 321, so the first copy was `daoris/309-321`. A copy's name is the open's and
   the claim's record sequences, unknown beforehand.

#### The count

All 55 lines came through the console seat from the stand-in. Nothing came through the desktop seat, and no agent
pressed.

- **39 changed something**, **11 were reads**, **0 were accepted and did nothing**.
- **5 were refused**: a redirect sent with the row's `version` (item 7); three claims that answered `pressTimeout`
  while staffing went on (item 4); and one claim refused stale, the stand-in's misreading.
- **By kind**: 7 set-up, 8 open, 13 claim (every one because Work does not staff what becomes ready), 12 redirect (11
  carrying the other maker's findings, item 16; 1 refused), 4 land (step 1 above lists three
  landings; what the fourth land press did is not recorded here), 1 abandon and 4 quit (two restarts for the copy
  budget, one to rebuild from `b634fb8`, and the last). These kinds add to 49, and the 39 that changed something and the
  5 refused add to 44; the stand-in's figures are given as counted and are not reconciled here.
- **Done by hand outside the console**: the registration file (item 1); about 109 copies removed (item 23); two host
  restarts for the copy budget; a branch kept so that a new task could carry an ended task's work on (item 8); and the
  stand-in's own words added to redirects.

### The second run

#### The run

Main `49f0f42` to `230b2ec`. Host 1 ran build `49f0f42`
(record version 31) in a fresh home; host 2 ran build `7ba3bb3` (record version 32) in a second fresh home. It ended
with piece 5 landed at `230b2ec` (record version 34); piece 2 stopped at the round limit, ready to land at `ebc2a54`
(kept as `daoris/304-316`); and the record's second task, 40869 (carrying task 30523 on), ended at Delivery's try
limit at `6a7daa1`, each time on findings of Daoris's own readers that the facts given after the first brief, in a
redirect and a note, were "not in the brief" (item 29).

1. Landed by Delivery on the land press: `96af2dc` (the builder role's sentence: after the last code commit, run
   `node tools/size-census.ts` and set every ceiling it marks OVER at the measured numbers, each ratio rounded up, in a
   commit of its own; the steward's answer to eight of the first run's fourteen failing readings having a ceiling
   must), `7ba3bb3` (the Copies fix, record version 32), `76195e0` (piece 4, a repository registered from Settings) and
   `8153db3` (piece 10, the count of step-ins as a reading in Records, record version 33).
2. The Copies fix took three tasks after the first run's (task 13423, step 2 above). Host 1's task 304 was abandoned by
   Delivery at its try limit (attempt 3 red on a test that passes alone and in its suite, item 27). Task 11240 was
   abandoned at its try limit: one red recheck counted for every later attempt of the unchanged commit (item 28). Task
   16307 landed. Each new task carried the last one's branch, as task 35990 carried task 309 (item 8).
3. Piece 2 (host 2's task 304, in the second home) stopped at the round limit, ready to land at `ebc2a54`, which Daoris's
   readings passed. The other maker's third reading found a code must (piece 10's contract on main says piece 2 adds a
   `stuck` cause to the step-in reading, and the reading has none) and a stale sentence (note 56 says record version 33,
   and the change takes 34). Pieces 3, 6, 7 and 8 build on piece 2 and were not opened. Piece 5 (task 310, starter roles
   taken automatically) landed at `230b2ec`, record version 34, after three fix rounds (the third was allowed because its
   only must left was a sentence).
4. Tasks that ended at a Delivery limit, each named. In the first run, task 309 (piece 1) ended at Delivery's try limit
   and was carried on by task 35990, which landed `29d361c`; task 46307 (piece 5) ended at the review limit and was not
   carried on, and piece 5 began again from main in the second run as task 310. In the second run, on host 1 (the first
   home), task 304 (the Copies fix) and then task 11240 ended at the try limit, carried on by tasks 11240 and 16307.
   Host 2 (the second home) restarted the record's numbers, so its task 304 is piece 2, another task. Task 30523 (this
   record's first task, on host 2) ended at the try limit, both its readings failing on facts its brief did not give, and
   was carried on by task 40869, which ended at the try limit too (item 29).
5. Item 18 is counted from the home's record. On host 1, 5 of 45 runs closed "broken launch", cause death, exit
   -637202177, 7 to 12 s after opening, all reader sessions. In each, the read-only reader began a Bash tool call
   (`git log`), the line was recorded `run.malformed`, the turn was cut and the launch ended: it is the read-only
   launch's policy ([note 56](56-sustained-use.md#k-unknown-lines-and-tools-piece-9): a tool outside its reads ends a
   read-only Claude launch), recorded as a broken launch. Delivery ran each reading again. That is the cause looked
   into, as the item asks. These are runs of all kinds. On host 2, 10 of 89 runs closed "broken launch", every one a
   reader session, each just after a read-only reader began a Bash call, exit -637202177, and Delivery ran each of those
   readings again, as on host 1.
6. Item 11 was proved in real use in this run: in host 2's record (the second home, build `7ba3bb3`), every reading ran
   on the builder's maker, and all of them, all 66 reader sessions, 32 wide and 34 close, are marked fall-back (fallback
   true, family Claude).
7. Item 21 was not met in this run either: no copy's first name met a branch of the same name.
8. Item 30 was met: three pieces built side by side on host 2 each first took record version 33, and the stand-in
   coordinated them by hand in redirects (piece 10 took 33, piece 5 took 34, and piece 2 also took 34 and needed 35).

#### The count

The whole count of the run: 59 lines, all at the console seat from the stand-in. The earlier figure, 50 lines, was up to
the first record task's open.

- **44 changed something**, **14 were reads**, **0 were accepted and did nothing**.
- **1 was refused**: a `land` sent with no version, the stand-in's error.
- **By kind**: 10 open, 11 claim (every one because Work does not staff what becomes ready: one per open, and one after
  Delivery released a task as stale when main moved), 9 redirect (each carrying the other maker's findings, item 16), 7
  land (1 refused; steps 1 and 3 above list five landings, and what the other land presses did is not recorded here), 1
  note (the stand-in correcting its own brief's count) and 3 quit; the rest were set-up and reads.
- **Done by hand outside the console**: the registration, twice (item 1); on host 1, before the Copies fix, about 40
  returned copies; the copies of the ended tasks; and a branch kept twice to carry an ended task's work on (item 8).
  On host 2, with the Copies fix, no copy was removed by hand: Copies held only the task copies.

### The third run

#### The run

Main `230b2ec` to `23330d7` so far. One host, build `230b2ec`, record version 34, a fresh home.

1. A second maker inside Daoris for the first time. A Codex account (Codex 0.177.4, a dedicated signed-in account home,
   never the person's own) was written into the machine settings beside the Claude account `ultra`, and the reader
   role's cast holds both makers: Claude sonnet first, then Codex `gpt-6.3-astra` at effort high as its next cast
   (`cast.next`). The repository was registered from Settings (piece 4's way), with no file written by hand: item 1 did
   not recur.
2. The first Codex readings inside Daoris met a fault (item 31): every one of 16 Codex reader runs, on two tasks, ended
   10 to 25 seconds in, closed "unexpected hook or MCP tool" (cause death). The account's home set no Windows sandbox,
   so Daoris read it as disabled; a read-only Codex launch refuses approvals, and with the sandbox disabled every
   command, even a read, asks, so each was "rejected: blocked by policy"; the reader then called Codex's built-in
   `list_mcp_resources`, and Daoris ends a launch on an MCP tool call. Delivery recorded each reading not run after
   four tries ("No valid verdict after four attempts. The reader did not exit cleanly."), which spent an attempt of
   each task. The stand-in reproduced it outside Daoris (a read-only Codex run with no sandbox could not read a file;
   with `windows.sandbox` "unelevated" it could), set `windows.sandbox = "unelevated"` in that account's config by hand
   (a step-in), and redirected both tasks to hand back their commits unchanged. From then on Codex readings ran and
   finished.
3. The first landing whose readings ran on Codex: `84443e6` (brief 90's document changes, task 25825, carrying task 613
   on), landed by Delivery on the stand-in's `land` press and pushed. Its readings: wide on Codex, fallback false,
   pass; close on Codex, fallback true, pass (it avoided the author's maker, then the wide reader's, and fell back to
   the later of the two, as built); at the land press the same again, wide Codex fallback false pass, close Codex
   fallback true pass. That proves item 16 in real use through the console: a reading that avoids the author's maker
   first, read by another maker inside Daoris. Every reading of the run after the fault followed the same pattern: wide
   on Codex not fall-back, close on Codex fall-back.
4. Also landed by Delivery on the land press: `23330d7` (the build stops repeating files in a copy: a copy's build ran
   with no OS environment variable, so `src/LeanBin.props` never took effect; task 32191, carrying task 619 on).
   Measured by its builder: a built copy of main's tree held 7574 files, 1273 MB, of which 159 MB were distinct
   contents, and `e_sqlite3.dll` 81 times in 3 contents; after, 5343 files, 127 MB with a linked file counted once, 125
   MB distinct, `e_sqlite3.dll` 28 hard-linked files of 1 content. In the run, copies made after it landed were 146 to
   371 MB built, against 1.3 GB before.
5. Tasks that ended at Delivery's try limit (item 8), each with its outcome, up to this task's open: eleven tasks in
   all, seven first tasks and four carry-ons. The first tasks: 613 (brief 90's changes, carried on by 25825, landed
   `84443e6`), 619 (the lean build, carried on by 32191, landed `23330d7`), 616 (item 28's fix, carried on by 32069,
   which ended at its limit too and was not carried on), 299 (piece 2 from `ebc2a54`, carried on by 59936, which ended
   at its limit too; piece 2 then stopped, for a question to the steward), 40398 (item 18's fix, carried on by 76520,
   still at work), 56133 (item 29's fix, ended after its land press, when the land-time readings found a new must;
   carried on by 86229, which ended at its limit too) and 64292 (item 31's fix, not carried on). The fourth carry-on is
   98950 (this record, carried on by this task). In each, the readings on Codex found new musts in every round, most of
   them paths through recovery, a detach and reattach, or two calls at once, so Daoris's own fix rounds did not
   converge within three tries (item 34).
6. Item 4 recurred twice: two claims answered `pressTimeout` while staffing went on.
7. Item 15's budget was met with the Copies fix on main (at 10:30 UTC): 12 copies, 9.4 GB of the fixed 10 GB, of which
   six were writer copies of finished tasks (one landed, five ended at a limit), each returned with "Cleanup
   scheduled" and never removed while the host ran (item 32). The stand-in removed those six by hand (each clean, its
   branch kept); copies held 3.1 GB after.
8. Delivery read again at the land press a candidate already read at the same commit and base, every time (item 33).
9. Item 30 was met again: item 29's fix took record version 35, which piece 2 held.
10. No reading by another maker was taken outside the product in this run: every task's readings ran on Codex inside
    Daoris. The Codex account's own records showed 20 % of its weekly window used after five hours.
11. Not on main when this run ended: item 18's fix (tasks 40398, then 76520), item 28's fix (tasks 616, 32069), item 29's fix (tasks
    56133, then 86229) and item 31's fix (task 64292).

#### The count

The count up to the open and claim of the task that wrote this record: 54 lines, all at the console seat from the
stand-in, none from the desktop or an agent.

- **43 changed something**, **9 were reads** (the status, open settings, watch home, five settings reads and the
  preview), **0 were accepted and did nothing**.
- **2 were refused**: two claims answered `pressTimeout` while staffing went on (item 4).
- **By kind**: 5 settings writes (the accounts; the registration; the registration again after brief 90's role text
  landed; two to take the Codex cast out and put it back around the fault), 1 accounts inspection, 16 open (this one
  included: 1 for piece 2, 8 for the small tasks and the fault, 7 to carry an ended task on), 16 claim (every one
  because Work does not staff what becomes ready; two refused), 2 redirect (both for the Codex fault, none carrying
  findings: Daoris's own readings were the other maker's), 5 land (613, whose land-time readings sent it into a fix
  round and it then ended at its limit; 25825, landed; 32191 twice, the first into a fix round at land, the second
  landed; 56133, which ended at its limit after the land-time readings). These are given as counted.
- **Done by hand outside Daoris**: the Codex account's Windows sandbox set by hand (item 31); six copies of finished
  tasks removed by hand (item 32); and the stand-in's words in the briefs that carried ended tasks on (item 8),
  including its decisions of scope.

## The build list placed

Items 1 to 16 are the first run's; 17 to 20 are the finish's; 21 and 22 are the third round's; 23 to 28 are from S4's
build's first two runs, and 29 to 35 from its second and third. Each is placed against
[`ROADMAP.md`](../../ROADMAP.md)'s steps, with the words of the step that would hold it, quoted from the roadmap or, for S4, from the contract
[note 56](56-sustained-use.md) that the roadmap's S4 follows, or the goal it serves, in other words. "New" means no step holds it.

| # | What the product could not do | Step | The step's words / the goal served |
|---|---|---|---|
| 1 | Register a repository from Settings or the console | S4 ([note 56](56-sustained-use.md#f-a-repository-registered-piece-4-done)), S6 | Done in S4 (piece 4): a repository is registered from Settings or the console, and `open` takes its folder and branch from the registration; S6: "A standing role at the door takes the person's words, finds or registers the repository" |
| 2 | Run declared programs with the user's profile | none | Fixed in the first run ([D41](../decisions/D41.md), `0ece9b1`) |
| 3 | Start an agent with what its tools need | S5 | "the person's environment (the host's own plus and minus names, with the record keeping the names and never the values)" |
| 4 | Answer `claim` in time while a slow copy set-up runs | S4 ([note 56](56-sustained-use.md#d-work-staffs-what-becomes-ready-piece-3)) | S4 (piece 3): `claim` answers at the staffing commit, as `open` and `redirect` do. Goals 6 and 8: a press should answer for what it did, and nothing should stall unseen |
| 5 | Say why a set-up failed, and stop retrying it | S4 ([note 56](56-sustained-use.md#c-the-bound-piece-2)), S8 | S4 (piece 2): one count per task of three confirmed failures, a set-up refused among them, after which the task is stuck, and a failed set-up keeps the last 40 lines of both streams, its step and its command; S8: "every unfinished task is held or waits on a named thing with a time". ROADMAP's earlier words, a stop after two failed sessions without a new commit, were replaced by it |
| 6 | Show a task's history as evidence | new | Goal 6: when the person looks, they can see what is going on; would join S7 or S6 |
| 7 | Take one version for a steer | S4, watched in the runs ([note 56](56-sustained-use.md#b-the-pieces-in-order)) | Goal 6: not built as a piece; fixed if it recurs in S4's runs, beside piece 7, where the holder of a task may pause, stop, redirect and abandon what it split |
| 8 | Converge a review round, or carry an abandoned task's work on | S4 ([note 56](56-sustained-use.md#c-the-bound-piece-2)), partly S6 | S4 (piece 2): at the review limit Delivery answers blocked, never abandoned, and the task is stuck; S6: "After three failed tries a senior agent looks before anything is abandoned"; the rule for fixes: "one that will not converge becomes one small design". Left: nobody makes the design, and nothing offers to continue a task |
| 9 | Keep a passing reading's text on the task | partly S5, S6 | S5: "every review and design is headed with its list"; S6: "how it was verified and by which makers". Left: a pass writes no note |
| 10 | Prove the checks itself | none | Done on 2026-12-20 by `chore/s3-small` (`cd8179a`), with no product code (D3): this repository's declared `checks` pass `--recheck`, so Delivery's proof runs the checks in its own copy and no longer reuses the builder's receipt |
| 11 | Mark a same-maker reading | S3, proved in S4 | Done on 2026-12-20 by `code/reading-makers` (`1426b48`): with one maker, both readings run on it and both are marked fall-back. Proved in real use in S4's second run: in host 2's record every reading ran on the builder's maker and all 66 reader sessions, 32 wide and 34 close, are marked fall-back |
| 12 | Land on the person's press with `autoLand` false, and name the hold at the console | none | Done before the finish by `code/land-on-press`, and met in the third round: the stand-in's press landed the piece with `autoLand` false, and the declared `--push` pushed main |
| 13 | Hold an agent to its role's standing text | partly S9, S10 | S9: "Every standing text has a name and can be traced to the sessions that loaded it"; S10: "the person's one list of rules (D11's ruler, changed) is compiled into each maker's own permission format at launch". Left: under D39 only a permission rule holds |
| 14 | Let a reader run the tests, the build or Git | S11b | "a reader may run the result in a copy that is thrown away" |
| 15 | Return its copies when the host quits | S4, watched in the runs ([note 56](56-sustained-use.md#b-the-pieces-in-order)) | Goal 8: not built as a piece; it recurred in S4's first run. Cause found there: the save refused every consumer copy for its ignored files. Fixed in Copies; a run that quits the host mid-build, one of S4's runs, still has to show it |
| 16 | Read with another maker, where same-maker readings passed what the other maker failed | S3 and the dated list | Code built on 2026-12-20 by `code/reading-makers` (`1426b48`) and proved in tests with two makers in the stub: S3's "A reading avoids the author's maker first, then the earlier reader's". Proved in real use in S4's third run, through the console: in the landing of `84443e6` a Codex account inside Daoris read the piece first, the wide reading on Codex not marked fall-back and the close one on Codex marked fall-back, both passing, at the candidate and at the land press ([third run](#the-third-run), step 3) |
| 17 | Send a ready task back to a builder with a redirect | none | Done after the finish by `code/redirect-ready`: a redirect on a task its last writer left ready (released or stopped), ready to land or with the person, unless paused or settling, staffs one whose start carries the words (note 49). Met in the third round: the redirect on ready-to-land task 3287 staffed builder 5118 at once, with no claim, and `land` was not offered meanwhile |
| 18 | Launch a reader reliably: 4 of 10 reader sessions ended "broken launch" (exit -637202177, 6 to 27 s after start, nothing handed back), and Delivery ran each again; looked into in S4's second run: 5 of 45 runs on host 1 and 10 of 89 runs on host 2 (runs of all kinds), every broken one a read-only reader session whose tool outside its reads ended the launch (note 56 K), a policy, and each cost a rerun. The policy stands. The reason now names the tool and reaches the person ([note 220](220-a-failure-and-a-reader-told-apart.md)), which tasks 40398 and 76520 had begun | S4, watched in the runs ([note 56](56-sustained-use.md#b-the-pieces-in-order)) | Goals 2 and 8: agents work without stalls, within the machine's resources; each broken launch's last lines and exit code are recorded in S4's runs, and the cause is looked into the first time |
| 19 | Keep an agent from acting machine-wide: all three builders ran `dotnet build-server shutdown`, which stops every .NET build server on the machine | this repository's role text, then S10 | Done on branch `chore/build-servers-land-push` (`5af0d5b`): the builder role in [`repository-settings.json`](../repository-settings.json) now says to build and test with `--disable-build-servers` so no server outlives the builder, and no longer names the shutdown; `rebuild-checks.ts` passes the option too. If a role's denial should hold it, S10: "compiled into each maker's own permission format at launch" |
| 20 | Show what a session did once the host is gone: the watch carries only a session's latest words, and the provider's transcripts were read by hand | partly S8 | S8: "every running session shows signs of life"; goal 6 |
| 21 | Keep a copy's branch name apart from the branches an earlier home left: a copy's branch is `daoris/{task}-{claim}`, a fresh home restarts the record's numbers, and the set-up only creates a branch, never picks another name, so every set-up of task 304 failed on the finish's kept branch | none, proof pending | Done on 2026-12-20 by `code/copy-branch` (`57cf017`): a copy takes the first branch name no branch holds, alone or with branches under it, `daoris/{task}-{claim}`, else `.2`, `.3` and so on, and leaves the existing branches as they were. Not yet proved in real use: neither of S4's first two runs met a copy's first name with a branch of the same name; whichever later run first shows it proves it |
| 22 | Settle a task a failed set-up left behind, short of abandoning it: the stopped task stays ready and offers `claim` | S4 ([note 56](56-sustained-use.md#c-the-bound-piece-2)), S8 | S4 (piece 2): a stuck task has one reason, shown in one line, and keeps its copy (after failed set-ups, none: Copies returns that copy whole, set-up output included, and records the removal as `copies.removed`; piece 2 builds the refusal's naming of any copy or branch left behind); S8: "every unfinished task is held or waits on a named thing with a time". A stop still releases the task to ready by design (note 49) |
| 23 | Return a copy that holds ignored files while the host runs: no consumer copy was ever returned, the 10 GB budget filled in about an hour, set-ups were refused and retried, claims answered `pressTimeout`, and a restart freed nothing; item 15's cause | none, done in S4's build | Done by `7ba3bb3` (the Copies fix, record version 32). Goal 8: agents work within the machine's resources. On host 2 of the second run no copy was removed by hand |
| 24 | Land a generated file the task alone changed: Delivery's preparation took the line's entry for every declared generated path, reverted a regenerated `docs/decisions/README.md`, and the recheck went red | none | Done by `b634fb8`, met in the first run and landed by Delivery |
| 25 | Give back a check copy: five writable check copies stayed held across a restart | none, done with item 23; note 56 does not list it | Goal 8, with item 15. On host 2 of the second run, with item 23's fix, every check copy was returned, so this had item 23's cause |
| 26 | Keep the console's output bounded: each change event carries every row whole, briefs and findings included (588 MB in four hours with four tasks in the first run; 195 MB in two hours and a quarter in the second) | new | Goals 6 and 8: the person can look without the watch growing without bound |
| 27 | Pass a test that fails only under the recheck's load: `Daoris.Driver.Claude.Tests` `RunTests.An_unexpected_writer_error_ends_the_opening` and `Daoris.Runtime.Tests` `ContextTests.Session_context_reports_the_entries_and_each_opening_across_restart(plain: True, how: "refused")` each turned a recheck red, and each passes alone and in its suite; each cost a task its last try | none | A fault in two tests, met in real use; falls under the rule for fixes (`ROADMAP.md`, what binds every step): a fault met in real use is fixed |
| 28 | Count one check run once: in task 11240 the recheck ran once at a commit and went red, Delivery's two fix builders handed back the same commit, and attempts 2 and 3 showed the first run's output, results file and time again, so the task reached its try limit on one run | new | The try limit is Delivery's (the declared `tries`), which note 56 C does not hold: its confirmed failures are a set-up refused, a start refused or expired, and a writer closing without an accepted submission, and a check run is not among them. Goal 8. Done by [note 220](220-a-failure-and-a-reader-told-apart.md): a program that failed runs again for each submission. Tasks 616 and 32069 had begun it |
| 29 | Judge a reading by the whole of what the person said: a reading judges the first brief only, and Daoris's readers called the person's later words, in a redirect and a note, "not in the brief"; two record tasks (30523 and 40869) ended at Delivery's try limit on that (the second run) | S5 (in part) | S5: "The reviewer's brief opens with the declaration's paths and the request as the builder last had it" (the clause says what the reviewer starts from; the person's later words in a redirect or a note are not named by it). Goals 6 and 8, in other words: what the person said after the first brief is part of what Delivery proves. Done: writers and readers are given [the same request](49-layer-5.md#what-a-session-is-given), the person's later words included ([note 209](209-answers-and-later-words.md)). Tasks 56133 and 86229 had begun it |
| 30 | Take one record version for pieces built side by side: nothing reserves the next record version, and a reader catches a clash only after a landing (the second run: three pieces each first took 33; again in the third, where item 29's fix took 35, which piece 2 held) | new | Goal 8, in other words: pieces built side by side should not clash on a version. Nothing holds it |
| 31 | Launch a read-only Codex reader on Windows whose account sets no Windows sandbox: it can read nothing, and Daoris launches it anyway and records a death (the third run: 16 of 16 Codex reader runs on two tasks) | new, with S8 related | No step requires a check of an account before a read-only launch. Related: S8's trial of an adapter. [Note 56](56-sustained-use.md#k-unknown-lines-and-tools-piece-9) K separates a launch's policy from unknown tools, so piece 9 does not hold it. Goals 2 and 8. The run used a manual change. [Note 218](218-limits-and-reading.md) supplies the setting for the reader alone. |
| 32 | Clean a writer's copy returned at its task's end: it is returned with "Cleanup scheduled" and never removed while the host runs, so finished tasks fill the copy budget (the third run: six of 12 copies, 9.4 GB of 10 GB) | S4 ([note 56](56-sustained-use.md#b-the-pieces-in-order)), with item 15 | Goal 8: agents work within the machine's resources. The cause is not determined: "Cleanup scheduled" is the message a return gives first, and the account does not say why the copies were never removed |
| 33 | Avoid a redundant reading at the land press: Delivery read again there a candidate already read at the same commit and base (the third run, every time) | new | Goal 8, in other words: no reading done twice when the existing reuse conditions hold. [Note 49](49-layer-5.md) requires fresh evidence when an input such as the author, the brief or the configuration revision changes, even at the same commit and base. The run's logs are not in the repository, so whether those conditions held on the reported presses is open. Nothing holds the goal |
| 34 | Converge a reading by another maker inside Daoris: it finds new musts every round, most of them paths through recovery, a detach and reattach, or two calls at once, and Daoris's fix rounds do not converge within Delivery's three tries (eleven tasks of the third run ended at the limit) | S4 ([note 56](56-sustained-use.md#c-the-bound-piece-2)), partly S6 | Item 8's cause in the third run; S6: "After three failed tries a senior agent looks before anything is abandoned"; and the rule for fixes that binds every step (`ROADMAP.md`): "one that will not converge becomes one small design" |
| 35 | Remove a built copy with a plain git, and publish the host: the lean build's staging (`23330d7`) put a package file on another volume than the tree under `obj/lean-store` by its whole source path (`C/Users/<user>/.nuget/packages/...`), 175 characters at most from the tree root, so in a copy (`<home>/copies/<32 hex>/`) paths passed 260: nine copies made after it could not be removed by a plain `git worktree remove` ("Filename too long") and needed long-path deletes, one of them 269 characters; and the plain `dotnet publish src/Daoris.Host` failed with NETSDK1152, each SQLite assembly listed once from the cache and once from `obj/lean-store` | none | Goal 8: a copy Daoris built must be removable, and the host must publish. Done: a staged file is placed at `obj/lean-store/pkg/<path relative to the NuGet package root>` (a file outside the cache under `abs/` by its whole path, a network path under `abs/unc/`, exact), within 150 characters of the tree root, which allows a copy root of 100; the cache original is removed from the build's copy-local lists and only the staged file is added, so publish lists it once. Measured on a real worktree at a copy's depth, built lean: the longest path 175 before, 149 after; a plain `git worktree remove` failed before ("Filename too long") and exited 0 after, and the plain host publish exited 0 |

Recurred in the finish: 1 (registered by hand again); 3 (worked around again in the account's text, with no press);
9, widened (wide 2221's pass of `f7462da` left the task when its candidate was replaced, and was recovered only from
the watch's events); 10 (the receipt was reused on `e99d8cd` and `f7462da`, and the checks ran only on `51a5cfd`, where
no receipt was left); 11 (the wide readings read `fallback false` and the close ones `fallback true`, all six verdicts on
the builder's maker); 13 (builder 1605 wrote no tests-first commit and used `sed`, builder 3094's tests-first commit never
fails, and builder 389's summary counted six of the seven commits); 14 (every reader had Read, Grep and Glob only); 15
(fourteen copies left); 16 (the other maker failed both candidates that five Claude readings passed). Not met: 4 (the
claim answered in time), 5 (the set-up did not fail), 6, 7, and 8 (Delivery's one fix round converged within the
tries). Done: 2, 12 and 19.

Recurred in the third round: 1 (registered by hand again); 3 (worked around again in the account's text); 4 (task
304's claim answered `pressTimeout` while its set-up ran); 5 (about 90 set-ups in 30 seconds, with no limit); 9 (the
four passing readings wrote no note on the task, since only a fix verdict returns findings); 10 (the checks on both
candidates and at the land reused a builder's receipt); 11 (the wide readings read `fallback false` and the close
ones `fallback true`, all four verdicts on the builder's maker); 14 (the readers' tools were Read, Glob and Grep
alone); 15 (ten copies left); 16 (the other maker failed `1bd1ba1` after both of the product's readings passed it);
18 (one of five reader launches broke). Related to 7, though not the same: the first pause was refused because the
set-up retries moved the task's revision faster than a press could name it, not because the row's `version` differs
from the revision. Met: 12 (the press landed
and pushed) and 17 (the redirect staffed a builder). Not met: 8 (the one fix round converged).

Done in S3's close, with no run: 10, 11 and 21, and 16's code; 16's proof waited on another maker inside Daoris, and came in S4's third run, through the console, in the
landing of `84443e6`.

Recurred in the first two runs of S4's build: 1 (the registration by hand, once in the first run and twice in the second); 4
(three claims answered `pressTimeout` while staffing went on); 5 (set-ups refused and retried while the budget was
full); 7 (a redirect sent with the row's version was refused); 8 (six tasks ended at a try or review limit, each named in step 4 of the second run: in the first run, task 309,
carried on by task 35990, and task 46307, not carried on, so piece 5 began again from main in the second run as task
310; in the second run, on host 1, tasks 304 and 11240, each carried on by a new task, 11240 and then 16307, and on
host 2 tasks 30523 and 40869, the second carrying the first on, both on item 29); 15 (about
109 copies removed by hand in the first run, about 40 on host 1 of the second); 16 (every DeepSeek reading was taken
outside the product); 22. Item 18's cause was looked into (the read-only launch's policy, above). Done in the two runs: 23 and 24. Item 25 had 23's cause. Items 26, 27 and 28 are met. First met in the second run: 29 and 30.

Recurred in the third run of S4's build: 4 (a claim answered `pressTimeout` while staffing went on, twice); 8 (eleven
tasks ended at Delivery's try limit, each named in step 5 of the third run with what carried it on, item 34 being the
cause); 15 (its budget was met: 12 copies, 9.4 GB of 10 GB, six removed by hand,
item 32); 30 (item 29's fix took a version piece 2 held). Met for the first time in the third run: 31, 32, 33, 34 and 35.
The account reports work on item 29's fix and does not report another instance of a reader rejecting the person's
later words. Item 1
did not recur: the repository was registered from Settings. Item 16 was proved in real use (step 3 of the third run).
Item 11's mark showed the other way: with Codex inside Daoris the wide readings were not fall-back and the close ones
were.

## Left to run

- The piece is on main at `90f46dd`, landed by Delivery on the stand-in's `land` press and pushed by the declared
  land command, with the product's two readings on record (wide 5576 and close 5996, both on the builder's maker) and
  the other maker's reading taken outside the product. It was the first of this repository's own work landed through
  the product. Its work's branches from the first run, `daoris/308-5190` and `daoris/9055-9058`, were removed in
  [S3's close](#s3s-close-2026-12-20). The finish's `daoris/304-307` was kept there for the steward to decide, and
  was deleted on 2026-12-20 before S4's first piece, its work being on main at `90f46dd`; its facts at `4cd76d0` stay
  above (step 12 of the first run, and item 10 of the differed list). S4's first run made a branch of that name again
  at main, before its first open, for item 21's proof, but its first open took task 309 and claim 321, so item 21 was
  not proved there (below).
- Item 16's proof is met. Its code is built by `code/reading-makers` and was proved in tests with two makers in the
  stub; the run is S4's third, with a Codex account inside Daoris beside `ultra` and the reader's cast holding both,
  Claude first. The landing of `84443e6` shows what the proof asked: each reading read first by another maker, the wide
  and the close readings both run on Codex, the wide one not marked fall-back and the close one marked fall-back, since
  it shares the wide reader's maker, and read by that maker's reader inside the product as one of Daoris's own
  readings ([the third run](#the-third-run), step 3). What is left of the dated list's item 1 is S1's other-maker half:
  the run at the window by the person, which is still to come ([ROADMAP](../../ROADMAP.md#the-dated-list)).
- Item 11 is proved in real use (S4's second run: in host 2's record every reading ran on the builder's maker, and all
  66 reader sessions, 32 wide and 34 close, are marked fall-back). Item 21 is not proved yet. A copy's name is the
  open's and the claim's record sequences, unknown beforehand (neither of the first two runs of S4's build met it: the first made
  `daoris/304-307` and its first copy was `daoris/309-321`, and in the second no copy's first name met a branch of the
  same name; the third run's account gives no proof of it). Item 21 is proved by the first later run that shows a copy's first name met by a branch of that name:
  that copy takes the name with `.2` beside it, the branch is left as it was, and the set-up goes on.
  The record's version is 34 on main ([note 36](36-microkernel.md#store-compatibility) says what each stores; 32 from
  the Copies fix of item 15, the change that returns a consumer's copy whole and records what Copies brought; 33 from
  piece 10, which makes a claim's staffing fact carry its seat; 34 from piece 5's starter cause), so a home made by an
  earlier build is purged before a run opens it.
- [D4](../decisions/D4.md)'s third point, that this repository is built outside the product's delivery, ended with
  this landing on 2026-12-20, at `90f46dd`, as D4 records. S3's proof's reading clauses, each reading read first by
  another maker when one has room and marked as a fall-back whenever it runs on a maker it would avoid, were met by
  item 16's run, S4's third, in the landing of `84443e6`.
