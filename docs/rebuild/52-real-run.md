# 52. The real runs: two changes from words to a landing, through the console

This is the first half of `ROADMAP.md`'s step S1, run twice. Each time one change on a fresh scratch repository went
from a request in plain words to a landing with a passing review, run by Daoris. A stand-in for
the person drove the [console seat](51-surface.md#3-console) and counted every command it gave.
The runs follow the window run of [note 48](48-first-use.md) and the first real run that left
differences 1, 2, 9, 10 and 11 to fix. The first run here used build `3410e2f`, which carries
those fixes. The fixes for its own differences 1 and 2 came after it, in the change that added
this note. The [second run](#the-second-run), on build `7e8e767`, which carries them, landed
with the six step-ins and nothing more.

## Set-up

- Build `3410e2f` (main). The Host's Debug output was copied to `_fixtures/real-run-44/app` and
  started as `daoris-host serve --seat console`, with `DAORIS_HOME` set to `_fixtures/real-run-44/home`
  and `DOTNET_ENVIRONMENT=Production`. A small relay kept the seat's standard input open
  between commands and sent each JSON line to it. Every line and every reply was kept with its time.
- One Claude account, `ultra`, with a dedicated sign-in home (`local/claude-ultra-2`, an Ultra
  plan) and a tool path holding Claude Code, Git, Node and .NET. It had no Codex account. The
  default Claude config was never used.
- Builder and reader were both cast `claude . sonnet . medium`, pinned to `ultra`.
- The scratch repository `tally` held `tally.mjs` (`sum`), `test.mjs`, `land.mjs` and a committed
  `daoris.json` with `unit` (`node test.mjs`), `review` (role `reader`, one reading) and
  `delivery.land` `node land.mjs` with `autoLand` true. `land.mjs` checks the appended head, tree
  and line, then fast-forwards the checked-out line.
- The request: "Please add an average function to tally: it gives the mean of a list of numbers,
  and 0 for an empty list. Cover it in the test." The stand-in did not tell the builder how to submit.
- The review is the builder's own maker, as the person chose for now. **It is a fall-back:** no
  other family was configured, and the other-family review remains open.

## Result

The change landed with a passing review, but only after the stand-in repeated the start text's
submission order to the fifth builder.

- Task 627: unit passed on `413eafc` (output `tally: ok`), and the review passed in one reading
  (session 1176, `claude-sonnet-5-5`, verdict `pass`). `tally`'s main moved
  `2ed7ce8 -> 413eafc` by `node land.mjs`, with proof by ancestry. The task reads Done with outcome landed.
- No row in any of the six sessions read "Unreadable provider response" (`views.diagnostic`). That
  covers system/init with `SavePlugin` and the newer system subtypes.
- The reader handed back, its run closed with exit 1, and it was judged clean
  (`handedBack true`, `unclean false`, `exit 1`). One reading was enough, so difference 10 is fixed.
- **The builder did not submit without being told how.** Three builders that had both doors called
  `hand_back` and never called `status`, and each time Work put the task back to Ready without a word.
  See difference 2.
- Builder spend reported by the provider: 5 turns, 0.102, 0.041, 0.017, 0.043 and 0.040 USD.

## Step-ins

The stand-in gave 43 commands. Reads (`status`, `open`, `evidence`, `watch` and the settings and
preview reads) were needed to see the state the window draws, so they are counted but not listed here.
These 19 changed something:

| # | Command | Why it was needed |
|---|---|---|
| 3-4 | `press settings write` (machine) | Both were refused as malformed JSON. The stand-in's own line builder had lost a level of escaping in the account's tool path. Not Daoris. |
| 5 | `press settings write` (machine, `accounts.claude: [ultra]`) | Add the account with its home and tool path. This is the console's form of Add account. |
| 6 | `press accounts inspect` | Check the new account. It read Signed in, Ready, the expiry and 13 models. |
| 10 | `press settings write` (roles builder and reader) | Cast both roles. |
| 13 | `press home open` (task 125) | Open the task with the request in plain words. |
| 14 | `press task/125 claim` | Staff it (session 180). |
| 18 | `press settings write` (doors) | Session 180 had no `status` or `hand_back` (difference 1). This declares both doors and allows them for builder, and `hand_back` for reader. |
| 21 | `press session/180 stop` | The doorless builder had committed and was waiting. Its doors were fixed at launch. |
| 23 | `press task/125 claim` | Staff again with the doors (session 292). It handed back without `status` (difference 2). |
| 26 | `press task/125 claim` | Staff once more without extra words (session 403). Same result. |
| 28 | `press task/125 abandon` | Retire the copy that already held the change, so the next builder would do the whole job. |
| 29 | `press home open` (task 627) | The same request on a fresh copy. |
| 30 | `press task/627 claim` | Session 682 made the change and committed `413eafc`, then handed back without `status`. |
| 33 | `press task/627 redirect` | **The workaround.** It repeated the start text's order: call `status` done first, then `hand_back`. |
| 34 | `press task/627 claim` | Session 778 called `status` done, then `hand_back`. Delivery took it from there and no further step-in was needed. |
| 43 | `quit` | Close the seat. The host drained and exited 0, and no process of the run was left. |

Had both defects below been absent, the run would have needed six changes: the account, the
check, the roles (no doors written), the open, the claim and the quit.

## Matched the notes

- The console worked as note 51 says. JSON lines got one reply each, keyed by `operationId`.
  `watch home` streamed changes, and the first press waited for readiness. `open` with
  `settings/accounts` was refused as an invalid place, since only `settings` is a place.
- A settings write with `replaces` and `revision` saved and was in force at once. The preview showed
  the resolved cast with an origin for each value. It also showed the account's `CLAUDE_CONFIG_DIR`
  and `PATH`, and once declared, `doors hand_back . status`.
- No repository registration was needed in that run, which read `open` as it was then: `home requirements`
  and `home open` took the folder and branch directly (since note 56's piece 4, `open` takes them from the
  registration), and `requirements` read head `2ed7ce8` with `unit` and `review`. Difference 5 of
  the first run did not block the console.
- Every builder brief ended with the proof branch's submission text. Work staffed each claim in the
  task's copy. Abandoning task 125 kept its branch, which had no landing proof, as note 49 says.
- Delivery ran unit in a proof, dispatched the reader with the patch and the unit outcome, landed,
  and returned the copy and the task branch.
- `quit` drained the host and exited 0.

## Differed (defects to fix)

1. **A fresh home offered a writer no `status` or `hand_back`, and nothing said so.** Fixed since
   the run.
   - Seen: the builder preview showed `doors: []` without a warning, and staffing went ahead,
     though the start text (`WorkService.Submission`) told every writer to call both. Session 180
     searched for `hand_back`, found nothing and said so in its reply. When it was stopped, the
     task went back to Ready without a note. The first run's set-up must have declared these doors
     in the window without counting that as a step.
   - Cause: a profile's doors came only from settings declarations. `Profile.Resolve` started from
     the full harness, the limit steps and the answer time, but from no door at all.
   - Fix: what a role may do by default is the role's setting, so the default sits beside the
     roles' other built-in defaults. Every role now starts with two built-in doors before any file,
     `hand_back` and Work's `status`, declared once in
     [`BuiltIn.json`](../../src/Daoris.Configuration/BuiltIn.json) and seeded by
     `Profile.Resolve` ([note 39](39-configuration.md#the-settings)). Each is allowed until a
     block refuses it or asks for it, and a file's declaration replaces it. A built-in has no
     origin, as no other default has, and the window shows it with no file. Work's door table
     takes `status` from there, so the declaration has one home. An outside file cannot add a
     door by either name. A writer that ends without `hand_back` now leaves a note, unless the
     person stopped the task, so a doorless writer whose session was stopped, as session 180's
     was, would no longer go back to Ready without a word.
   - Rejected: a refusal at staffing or a warning in the preview. Either still makes the person
     write the doors by hand, the step this run counted. Also rejected: Work adding its doors to
     the start it sends, since it would bypass the role's setting, the gate's profile and the
     preview, and could not be refused. And rejected: having the host hand Work's declaration to
     Configuration at start. The built-in profile is static (`Given.BuiltIn` and the settings rows'
     built-in values read it with no home), so a default supplied by composition would not live
     where the other defaults do.
2. **A writer that called `hand_back` without reporting done was released silently.** Fixed since the
   run.
   - Seen: sessions 292, 403 and 682 all called `hand_back` with a done summary and never called
     `status`, though both doors were offered. Session 682 did the change from a fresh copy. Each
     ended Done in the session list while its task went back to Ready. The start text alone did not
     get a submission from Claude Sonnet.
   - Cause: `SettleAsync` (`src/Daoris.Work/Sessions.cs`) submitted only when the task already
     read `done` and fell through to `Released` with no text otherwise. The `Unsubmitted` note
     covered only the opposite order: done, then no `hand_back`.
   - Fix: two doors did one job, saying the work is finished, so one goes. A root writer closes
     successfully only by calling `hand_back`, so that close is now its submission. `status` no
     longer takes `done`: it reads a task and reports `working` or `abandoned`. The checks
     `done` made move to settlement. A `hand_back` before every child settles or while the task
     waits submits nothing and releases the task with a note saying why. A retrospective that hands
     back before reading its source, or without a proposal, hands nothing off and says so. A writer
     that ends without `hand_back`, unless the person stopped the task, releases it with the
     `Unsubmitted` note. The start text now says to commit, then call `hand_back` with a short
     summary.
   - Rejected: keeping `status done` and counting a `hand_back` alone as done as well. That leaves
     two ways for one job. Also rejected: refusing `hand_back` before done with a reason the
     agent reads. The runtime serves `hand_back` and would have to ask Work, a layer above it, before
     closing, and it keeps a two-call order that three builders in this run did not follow.
     `hand_back` stays because it is the runtime's one way for any session, reader or helper, to
     end with a result.
3. **Daoris did not mark a same-maker review.** The reading read `fallback false` and
   `singleFamily false` (the reader's flag, now `fallback`), with family Claude for both builder and reader. Note 49 then avoided only
   the previous *reader's* family, so a first reading on the builder's own maker carried no reason
   in the record. This note marks it as a fall-back by hand. Note 49 now avoids the author's maker
   first and marks a reading on it as a fall-back.
4. **The reader's turn has no token reading.** Its usage row has no input or output, while each
   builder turn reports both. This is the first run's difference 12 again, for a turn that ends at
   hand-back.
5. The reader passed without a tool use besides `hand_back`. It judged the patch and the unit
   outcome in its brief, which is what the brief asks for, but it never opened the proof.

## The second run

The run was repeated on build `7e8e767` (main), which carries the fixes for differences 1 and 2.
It used a different change. The stand-in again wrote no doors and did not tell the builder how
to submit. **It landed with the six step-ins: the account, the check, the roles, the open, the
claim and the quit.**

### Set-up

- As the first run: the Host's Debug output, built from `7e8e767`, was copied to
  `_fixtures/real-run-54/app`. It used a fresh home there, `DOTNET_ENVIRONMENT=Production`, the
  console seat and the same relay and send helpers.
- The same account `ultra` with the same home and tool path. Builder and reader were cast
  `claude . sonnet . medium`, pinned to `ultra`, with no `doors` in any file.
- A fresh `tally` holding `sum` and its test (head `68464ff`), `land.mjs` and a committed
  `daoris.json` with `unit` (`node test.mjs`), `review` (role `reader`, one reading) and
  `delivery.land` `node land.mjs` with `autoLand` true. `land.mjs` checks the candidate's tree,
  the line's head, that the line is checked out and that the checkout is clean, then
  fast-forwards it.
- The request: "Please add a function to tally that gives the largest number in a list, and null
  for an empty list. Cover it in the test."

### Result

- Task 121 was claimed once. Builder session 176 read the files, added `max(numbers)` and three
  assertions, ran the test and committed `fcf9578`. It looked up `hand_back` with the tool search,
  then called it with a summary of the finished change. It never called `status`. The run closed
  with exit 0. It handed back a finished change, not a question and not a report of being stuck,
  so this run did not show what Daoris does with either.
- That `hand_back` submitted the branch. Unit passed on `fcf9578` (`tally: ok`). Reader session
  567 (`claude-sonnet-5-5`) passed it in one reading, with one finding that did not block: spreading
  a very large list into `Math.max` can throw a `RangeError`. `tally`'s main moved
  `68464ff -> fcf9578` by `node land.mjs`, with proof by ancestry. The task reads Done with
  outcome landed and no notes. The copy and the task branch were returned.
- About 33 seconds passed from the claim to the moved line. The builder used one turn: 10 input
  and 648 output tokens, 0.107 USD reported by the provider.
- No row in either session read "Unreadable provider response". The reader read `handedBack true`,
  `unclean false`, `exit 1`, as in the first run.

### Step-ins

The stand-in gave 15 commands. Nine were reads: `status`, two settings reads (for the hash and
revision), `open settings` (to read the inspect's result), `requirements`, the builder preview,
`open home` and `evidence` for both sessions. These six changed something:

| # | Command | Why it was needed |
|---|---|---|
| 3 | `press settings write` (machine, `accounts.claude: [ultra]`) | Add the account. It saved on the first try. |
| 4 | `press accounts inspect` | Check it. It read Signed in, Ready, the expiry and 13 models. |
| 7 | `press settings write` (roles builder and reader) | Cast both roles. No doors were written. |
| 10 | `press home open` (task 121) | Open the task with the request in plain words. |
| 11 | `press task/121 claim` | Staff it (session 176). Nothing else was needed until the landing. |
| 15 | `quit` | Close the seat. The host drained and exited 0, and no process of the run was left. |

### Matched the first run

- The console, the settings writes, the preview's origins, `requirements` (head `68464ff` with
  `unit` and `review`) and the landing behaved as in the first run and as notes 49 and 51 say.
- No repository registration was needed. The builder's brief ended with the submission text,
  now "commit in this checkout, then call hand_back with a short summary".
- Differences 3, 4 and 5 held unchanged. In that run the same-maker review again read `fallback false` and
  `singleFamily false`. The reader's usage row again had no input, output or cost. The reader again
  passed without a tool use besides `hand_back`, judging the patch and the unit outcome in its brief.

### Differed from the first run

1. With no doors in any file, the builder preview showed `doors hand_back . status`, each
   `allow` with no file as its source. Difference 1's fix held.
2. One builder and one claim were enough. `hand_back` alone submitted, with no `status` call, no
   redirect and no abandon. Difference 2's fix held.
3. The builder named the function `max` where the request said "the largest number". The reader
   accepted the name.

## Left to run

- Run the other-family review when a Codex account is ready.
- Differences 3, 4 and 5 remain open.
