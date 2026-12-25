# Fix log

Root cause, fix, and verification for non-trivial defects — the record version control cannot carry:
a diff shows what changed and never why the old behaviour was wrong. Newest first. The knowledge
service indexes this file per entry, so a sibling can ask "has anyone hit this" without opening the
repository.

Defects before the rebuild (D4) are in the reference area's copy of this file (`local/reference/docs/FIX-LOG.md`).

## The gallery's checks stood seconds from their own two minutes

They took 114 of their 120 seconds within the page tests, so a machine shared with other tests turned them red without a fault. No state hung, and the ones
left over were always the same because the run goes through [`checks`](../src/Daoris.Page/src/gallery/interactions.ts) in its order, whose slowest
state, `history`, stands near the end. Building took 5 seconds, opening Edge 1, and a page loads from Edge's own compiled copy. Two thirds of a frame's
time are its check. The waste was ours: the gallery was built with React's development build, which took a third of the processor time and tells most of
what it finds to a console that nobody reads. It is built with the React that ships now, and with cheaper frames a fifth window fits beside the four.

| 335 frames, three runs each | Before | After |
|---|---|---|
| Alone, the machine 5 to 11% busy | 76 to 77 s | 51 to 54 s |
| Beside sixteen threads that never rest | 134 to 138 s | 83 to 89 s |
| Within the page tests | 111 to 114 s | 83 to 86 s |
| Processor time alone, and cores at work | 352 to 364 s, 5.0 | 255 to 275 s, 5.5 |

The checks lost one thing. React's development build freezes props and styles, so a component that writes to them failed there, and it passes now, as it
does for the person. The rest is as it was: with every `memo` taken out of the page, both builds report the same 147 and 115 components drawn again. Of 695 pictures none
differs by more than 223 dots, and where we looked they are the rings that turn. Not taken: waiting for one animation frame instead of two (9 seconds less, but what must not
move would be looked at a frame earlier), frames without a rate (8 seconds less for a quarter more processor) and six windows. What is left is
the page's own work, almost half of it styles and layout, and the waits for a frame.

## Opening Daoris made old conversations look new

A conversation answered at 00:15 stood at "3 min" in the sidebar and at 01:55 on Home after Daoris was opened again at 01:55. Nothing had been
said. Its program was still there when Daoris closed, idle, and all the runtime writes about that on opening is `run.closed` with the reason
`lost`. `SessionHeader` took the time of whatever fact came last. The page orders by that time as well, so what had just been used on closing went
to the top. The unread mark goes by `EntryNavigation.News`, and the host's own order by that and by a conversation or a turn that begins and a
message that comes. Both had stood still.
The time now asks the same rule: at rest only news and words that come or change move it ([note 91](rebuild/91-history.md#one-list-one-search)).
The views' test failed on the old code. The record of that evening, put through the view again, keeps all five
conversations at their times and in their order over every opening after their work was done. Earlier openings found work cut
in the middle, and there the time moves as it should.

## An agent stopped in its first seconds could not go on after a restart

In a trial Daoris was ended by force just as a reader's first turn began. Reopened, Claude exited on each of three launches with the same
mark. The session failed and its work came back as abandoned, "its run ended: broken launch". `ClaudeDriver` had checked only that
the transcript was there. It was, with two lines of Claude's own and no conversation. Claude said so in a `result` before the handshake,
and the codec took any result outside a turn for a broken launch, which is retried with the mark it had.
The `startup_failure_reason` of that result, `resume_target_not_found`, now refuses the mark
[as a missing transcript does](rebuild/42-claude-driver.md#the-window-and-its-mark), so the run opens cold with its whole window and the
waiting input. In the trial before, stopped at the same point, the file was not there yet and the run went that way. Claude Code 2.1.355 gives
the same line for a transcript of those two lines in an empty account home. The driver's test failed on the old code with a run in place of the refusal.
Ended at that very point with a signed-in Claude, the old build stopped the session both times it was tried. This one opened cold and answered once, both times.
## A gallery run blamed its frames for a browser that was gone

The checks of the page once counted a frame as answered although its Edge had been ended. Two orders lead there. Edge's helper processes can end before
it, and it then still says of an open frame that its page did not open (`net::ERR_ABORTED`). Or this process is held past a frame's deadline, and
the deadline fires before the browser's end is heard. The first even lost the reason why the run ended. `visit` now asks the browser for a sign
of life before a fault counts against a frame, and the end of the browser answers for all that were open. It first asked after a window that did not
open too. That cost another half minute where a browser never answered, and hid the reason, so it is gone. The test ends the helpers first,
which failed every time before. The earlier test, eight at once, went from 0 of 48 to 48 of 48.

## A connector's test waited for an answer that could not come

On a busy machine the test of a session's connector hung in about one run of six, and the checks ended it after a minute. The connector was well: in
every hung run it was up, had answered the first call and nobody had asked it to stop. The scripted driver ends a held turn once the call a test
proposed has its result. The test proposed the second call of that turn by hand, so the two raced. Where the end came first, the runtime recorded
that nothing of the call had happened (`act.cutoff`), and the test went on waiting for an outcome. With the assertion that one turn makes both
calls the old test failed 24 times of 24. The turn now makes both itself, as `Scripted.Tools` is for, and a second test with the same habit
waits for the turn's end. Each passed 96 of 96, twelve at once.

## A changed date never reached the one who was writing

In a run the person moved a date and asked the coordinator to tell whoever was at work. The card for giving work out writes
`split` alone, and `Profile.Resolve` refused every starter action nobody gave, so the role had no `redirect`. `Team.Home` told it
to call that all the same. It fell back on `reassign`, which waits for the person, and meanwhile the work came back with the old date.
`redirect` and `stop` now go as `split` does until a setting speaks of them, with its origin
([note 224](rebuild/224-handing-work-on-from-settings.md#changing-and-stopping-what-was-given-out)). The words that name such a tool also hold for a
role without it. A host test goes from an empty home through the presses of the page to the change in the writer's hands.

The copy of the starter roles had written both by name. They counted as the person's own choice and stayed when `split` was taken back. The
templates name neither now, so a starter follows `split` as any role does.

## Words filled in by another program were shown and then lost

The editor read its text back on an `input` event alone. Setting the value through the system's accessibility replaces the
text without one, so the hint stayed over the words, Send stayed off and the page had nothing to keep. A fill during a composition also
left the box waiting for an end that the browser never announced. The editor now watches its own content and reads what no
event announces. Eight checks in a real browser cover fills, real keys and a real composition
([note 234](rebuild/234-words-from-outside-the-keys.md)).
## An archive with a new page on the old desktop was reported as good

In a trial of a Shenora candidate the version was given in `Directory.Build.rsp`. The restore inside `dotnet publish` did not use
it and resolved the published packages, while npm had installed the candidate's page. `tools/desktop.ts` looked for files and never
at versions. The version check could not help: it read `package.json`, which names a file for a candidate and so failed on right and wrong alike.
Both now go by what was resolved, locked and installed, [against the version the tree declares](rebuild/235-one-version-in-an-archive.md).
The two archives of the trial, put through the command again, are told apart. The same look found that a finished page was kept
after its packages had been installed anew, and that a tree unpacked inside a checkout was stamped with that checkout's commit.
## An unpacked desktop that could not show its page said so badly or not at all

Seen by breaking a copy of the archive in one way at a time. Without WebView2 or without the page, `MainForm` caught the failure
and showed the library's own message in a dialog while the host still ran. It then closed as if the person had, so the program ended with 0.
Without the page's script Shenora answered 404 and nobody listened: the document itself had loaded, and the window stayed blank for
good. The same happened with a script cut in half, and with `DOTNET_ENVIRONMENT=Development`, where the window waits for a page
server nobody runs. The window now hands any such cause to the caller that already told a lost page, [after everything has
stopped](rebuild/233-first-start.md). The window tests failed on the old code by running into their bound behind the dialog or the blank page.

## The window went blank as a companion went on with a task

After the handover the live list could already have just a heading for that task. A press still in sight put the heading
back among unfinished tasks, so the next paint read a revision (or, when sorting, a holder) from absent details. The
list now takes only full task rows, even with a press on record. The unfinished-work test renders a heading after the
reply and again with the details restored. On the desktop the work itself continued and the result survived the reload.

## Checking one task turned the next greeting into a task too

After one companion handed in work for a check, choosing another for a plain conversation still left the check on.
The submitted draft kept the previous request for review with its place and people. A successful submission now clears
the review choice with the title, keeping the people and the place. The opening test covers the next draft. This came
from a real greeting sent to the incoming companion outside the project.

## An interrupted handover could lose the room, the answer or the author

Stopping a delegated part marked it as dropped. Giving that same part to somebody else without new words left the mark
in place, so the conversation never heard the result. A replacement that failed to start could instead send the room back as
abandoned. Giving the work resets the mark, and after a handover a failed start or a failed session leaves its room ready
to try again. A part that never changed hands still reports failure to its lead.

While the first writer was stopping, learning used the incoming role and companion on the task. It now uses the writer
recorded when the session was requested. TransferTests exercise the stop race, a failed sign-in followed by a third
writer in the same room, a single answer home, and lessons for both audiences during the overlap.

## A successful Grok skill refresh looked like a broken turn message

When a second companion arrived, Grok printed a reply to its own `skills-reload` between our numbered requests. Reading
that string as our numeric request id made a good reply look malformed. The Grok dialect recognises the reload count.
The ACP turn test feeds the observed reply beside a broken line and verifies that the prompt still ends normally.

## Choosing another folder left a route to the wrong conversation

After a refused start, changing the folder left the previous folder's owner and its Open the conversation button
beside the new choice. The notice now compares the submitted folder with the current one. An unsent draft still has
its own way back. The window test changes folders after a refusal and checks both the notice and the words.

## A project's background could not be kept without a reason, and the page said the wrong thing of who gets it

*Add* stayed grey until *Why* was filled in. The page and Work both held the person to the door that asks an agent for its reason.
The person's own request is now checked without it, and the agent's door is unchanged. The form also said that words to an agent
stay in its conversation, though Work puts what a task's writer is told on the task, and it did not say that a direct
conversation goes by a lesson from the next message. The page now tells these cases apart by who has the task. New tests of Work
and of the page fail without this. See [saying a thing where it belongs](rebuild/225-where-words-belong.md).

## Home showed Work's instructions to the agent and what its tools returned

While answers came back to a conversation that had handed work out, its row said *Work handed out from this conversation has
come back. Tell the person …*. While the agent worked, it showed the raw output of its tools. The row took the newest entry of
the conversation, and entries are worded for the agent. The box showed waiting entries the same way, *continue* included.
What an entry is and who sent it now decide, and a return or an answer reads as the page already showed it. Nine view tests
and two of the page fail without this. See [what a conversation says outside its own page](rebuild/223-words-for-the-person.md).

## An outdated result was offered for download until its correction came back

A person changed the time in a notice while it was being read. The old notice stayed under *Result* with its download and no
word about the change, and a version that had passed vanished instead. The page called a version old only when it could see a
newer one, and Work kept the last version for the next writer alone. Work now says for each version whether the request has
moved past it, by the order of the record, and every place shows that.

The reader that was let go read as one that could not finish. The history told every closed reading without a verdict as a
failure. A reading that no longer decides anything is now told as that, before its session closes. Six view tests and one
through the host fail without this. See [which result is the one to go by](rebuild/222-current-result.md).

## The first edit in a working copy could stay out of its commit where the repository is on a network drive

Git tells a changed file by its length and its time in whole seconds, and trusts them only where the index is younger than the
file. The copy's files are dated here and its index by the share, whose clock was 2 s ahead. An edit of the same length in the
second the files were written in was missed, with a clean status. It showed as a landing test that failed now and then, and
only when started from PowerShell, whose Git is quick enough to leave the edit in that second. A copy with two clocks is now
handed out once that second is over, also after a merge. The return asked the same Git and deleted a copy as unchanged with
such an edit in it, so there the save now reads every file. See
[repositories on a share](rebuild/160-repositories-on-a-share.md#working-on-one-and-landing).

## On a network drive a landing could take a lock its holder still had

A lock file names its process, and the file's time told whether the id had since gone to another one. On a share the server
gives that time. With its clock behind, a tool that had just begun seemed younger than its own file. The time now counts only
where this system's clock gave it. The case dates the file before its holder on a real share. See
[repositories on a share](rebuild/160-repositories-on-a-share.md#working-on-one-and-landing).

## With Daoris's home on a network drive no working copy could be taken

Copies between drives go through a junction, and only where it leads was checked, not where it is kept. A share refused it as
a denial, which ended the take, or made one that the server follows to its own drive. Hal now says that no link can be kept
there, and the copy stays as Git makes it. Every earlier test had the home on a drive here.

## Two files received with a question looked alike and were absent from the materials list

The list collected briefs and messages only. A question had the right file addresses but the page
had no recipient versions to distinguish their cards. The runtime and the view now use the same
numbers and the page refreshes the list when a question arrives. See [the three sheets](rebuild/208-a-report-after-restart.md).

## A question waiting in a busy conversation could disappear on restart

An unread request died with the receiving process. Its sender was told the other agent had
stopped. The runtime now distinguishes that case from a question already taken up. It can send
the unread question again and reserve distinct numbers for revisions on the way to the same
recipient. See [the exchange between projects](rebuild/205-between-conversations.md).

## Closing the desktop could replace the writer and eventually stop the task

Closing Daoris counted against the same retry limit as losing an agent. Each attempt began from
the request, leaving behind the writer's messages and unanswered questions. Recovery now keeps
the writer's session and records the continuation once. See [the restart cases](rebuild/204-the-same-writer-after-a-restart.md).

## The window reopened at the end of a conversation and lost an unsent plan

Reading positions and the form for distributing work lived only in the window. The desktop saves
the line and draft with the recent places on this machine. A handover now points back to the
lines where the work left and returned. See [going on tomorrow](rebuild/206-going-on-tomorrow.md).

## A Codex conversation lost its thread on restart after changing effort

The description of `helper.start` included the current effort. Changing it changed the fingerprint for
the tools in the thread. The same inputs reproduced both recorded fingerprints. The description now
keeps the stable model identity. See the [thread check](rebuild/207-a-thread-found-again.md) and
[the live run](rebuild/208-a-report-after-restart.md). A separate test of a real fallback exposed an
ambiguous join between earlier requests and the current one. The plain drivers now mark the history
at both ends when a new message follows it.

## A file dropped into the desktop never arrived in the draft

The Windows host had already prevented navigation. The desktop page took that to mean another editor
had accepted the files. Editors that take a drop now stop its propagation. A cancelled default action
leaves the draft eligible to take the files. See [the desktop run](rebuild/208-a-report-after-restart.md).

## An overdue reset could leave the conversation waiting indefinitely

A busy session or a sleeping computer could outlast the lease on a reminder. The kernel then rejected the
acknowledgement and rolled back the action. Since the notice was delivered only once, there might be nothing
left to wake the conversation. The same loss could keep an idle program open or leave a message unanswered.

The runtime now puts the notice at the front of the session's existing inbox without its expired receipt.
The session reconsiders it after releasing the account lock. The original pending move test passes. The four
expired notice cases in [NoticeTests](../tests/Daoris.Runtime.Tests/NoticeTests.cs) failed with the change
removed and passed when restored. See [delivery](rebuild/43-once.md).

## A completed draft of a companion or a role appeared to have failed

The drafting window looked only for a question from the agent. A normal answer in a free conversation goes under earlier
conversations with the state Replied. Its text is in Latest. The host had a complete draft, yet the window said the conversation
had ended without one. The shared reader now takes that answer and still treats a stopped or failed conversation as ended.
The companion test reproduced the failure with a Replied row. Both drafting tests passed after the change. Reopening the desktop
then filled in the name and habits from the original model answer without starting another conversation.

## An opening kept the wrong duties after a change of project

The opening resolved a role when a companion was chosen. Moving the draft to a different project or changing the assignment
left the old role in the box. The opening now resolves everyone at the destination and remembers whom the person explicitly
assigned in the draft. The two cases failed before the fix in the tests for usual companions. See [note 166](rebuild/166-where-a-companion-works.md).

## A project on a network drive could be registered twice and took seconds for each commit

A folder registered by its mapped letter was taken again by the share's name, so the map had two repositories and a task two destinations.
A commit of 41 manifests there took seven seconds to show, against a few milliseconds on a drive.

Configuration compared the two names. It now compares the identities of the two folders, which it reads through a lease it opens anyway. The time
went into the library, which opens a repository again for each file. On a share that is over a hundred milliseconds each, so Git now reads a
commit's list and more than three files there, and the library stays the way where Git does not run.
`Either_name_is_one_repository_and_a_commit_by_one_is_seen_by_the_other` waited ten seconds in vain for the refusal on the old code.
[Note 160](rebuild/160-repositories-on-a-share.md) has the measurements and what was not tried.

## A checkout in WSL lost its scripts and links and could not be cleared

A repository in a distribution's own files had its checkout written by Git for Windows, through the share. The share takes no executable bit
and no link, so scripts answered `Permission denied`, links were text files, and Git in Linux reported each as changed. A declared setup
script was `NotRunnable` on Windows, which refused the whole take. Deleting through the share left links that lead nowhere and folders
closed to writing, so such a return stayed pending for good.

The cause was one: a system worked on files another one keeps. Checkout files, declared programs and tree deletes now run in the
distribution that serves the folder. References stay here. On a drive, where Windows does keep the files, both Gits are told the same about
links. `Scripts_and_links_work_there_are_saved_as_they_are_and_only_what_was_made_is_cleared` failed at the take before.
[Note 154](rebuild/154-wsl-files.md) has the measurements and what stays different.
## A repository whose `.git` was replaced was never followed again

Rename a broken `.git`, put a fresh clone's in its place and commit: the dependencies stayed at the old commit, and nothing said so.
Asking for a refresh read the new commit once and left the watch where it was, so the next commit was missed again.

Windows follows a watched folder by its handle. The subscription went on, on the renamed folder, and only a watch that ended was ever
opened again. The watch now tells a rescan when its folder leaves the name or another comes to it, and
[LineWatches](../src/Packages/Daoris.Repositories/LineWatches.cs) compares the identity each look meets with the one its watch began on.
`Each_line_is_followed_by_itself_through_a_linked_checkout_a_new_neighbour_and_another_git_folder` waited 20 seconds in vain on the old
code. [Note 155](rebuild/155-following-lines.md) has the rest of that path.

## A disposed program's children still ran and held its folder

`ITree.DisposeAsync` on Windows waited for the program itself. What it had started was being ended by then and was not yet gone,
so a caller that deleted the folder next could be refused. In a probe of 25 rounds with three children each, every round found a
child alive and its file held after a program had ended by itself, and 3 rounds found one after a kill. A group was not affected,
as its end already checked every program in it.

The cause was that the end of the job was taken for the end of its processes. The tree now lists the job's members just before it
ends the job, and the disposal waits for each of them and then for a count of zero, within the ten seconds an end has. Both cases
are 0 of 25 since. `A_tree_is_released_only_after_what_its_program_started_is_gone` failed in both variants on the old code.
[What each end promises](rebuild/148-ending-programs.md#what-each-end-promises) now says it for every caller.

## A file being written in a room said it had changed

Plain work has a room, which is a folder with an identity and no repository. The window opens a conversation's files by the
lease of its folder. Copies then asked every leased folder for its registration and commit, so a room's file answered `changed`
and Git was needed to say even that. The room's result opened, because a kept file has no lease.

Copies now checks a room by its folder's identity before and after the read, starts no program, and answers `noBase` where changes
are asked for. `What_a_writer_is_making_in_a_room_opens_without_Git_and_only_while_it_is_that_room` failed with
`("changed", null)` before, and holds a replaced folder to `changed`. The cause was one path for two kinds of place, so
[the folder and the registration](rebuild/146-repositories.md) are now separate.

## Host's tests were cut off and read as a run that would not exit

The caller stopped Host's tests at 80 seconds while a new case was starting. VSTest printed
`Passed: 100` along with `Test Run Aborted`. The original file name filter matched no tests and
exited 0. Retrying with the class name picked up 13 files sharing one partial class, `LifetimeTests`.
xUnit ran all its cases in series.

Each subject now has its own class named after its file. The classes share fixtures. If the host
fails, a wait reports the cause immediately. Previously it reported a cancellation after 20 seconds.
If a process ends before it can clean up, the next run removes only folders with a scratch marker
and the ID of a process that has ended. This also covers folders locked by a loaded extension.

`FixtureTests` covers all three waits and cleanup. In a monitored run of 67 cases the test host
exited within a second of the last case. Check the exit code and the number of matching tests.

## Copies never returned a check or reading copy

Defect: no consumer copy (Delivery's checks and readings, a proof) was ever returned, and a copy that failed
before it was held was left too. Root cause: the save refused a checkout holding ignored files, and every such
copy held some: the declared set-up's build output and the files Copies carried in. So cleanup stayed pending;
in S4's first run 21 copies held 11.9 GB against the 10 GB budget, every new copy was refused, and a host
restart freed nothing. Fix: a consumer's copy is returned whole when its consumer ends, ignored files included;
a task's copy keeps its guard, but what Copies carried in and what the set-up made (recorded by exact file as
what was brought, each set-up folder one entry by its own size) do not block its return; a copy that fails
before it is held is returned, only its ignored files unsaved; record version 32. Verified by the tests of
`Daoris.Copies.Tests` (written first, failing on main's behaviour) and the rebuild checks.

## A service's programs could not run this repository's .NET tools

Hal gives a program only `SystemRoot`, and the host handed its services only its `PATH`, so
`dotnet restore` failed (NuGet: "Value cannot be null. (Parameter 'path1')") and a real run stopped
at staffing on `copies.setup`. The host now hands its services its profile and program folders with
`PATH` (`ProgramEnvironment`) for declared programs; Daoris's own Git keeps the `PATH` alone (D41).
Copies', Delivery's, Plugins' and the terminal's tests check who receives them.

## EOF left input controls on a blocked command

Runtime refused new lines at EOF but waited for the writer to finish before telling Views.
The command now publishes the same state it uses for acceptance as soon as input closes.
The Host test fills an unread pipe, sends EOF, checks the refusal and controls, then cancels.

## A failed draft preview warned that an action might have taken effect

Page routed query rejections through the press timeout handler. A failed query now reports
the unavailable reading and keeps the bridge diagnostic. The gallery checks both languages
and delivers two draft replies in reverse order to verify that the newer preview stays visible.

## Machine polling and draft edits retained every sample id

Host bound each two-second load sample and each impact preview for the seat's lifetime.
These reads now check existing bindings without adding one. The Host test reuses each id
for a disk read and checks that a later sample respects the disk operation.

## Shared resets combined different logins with the same name

Views dropped account identity before grouping windows at a reset. It now groups the
facts for each account scope before applying display names. The Views test replays a
previous login alongside its replacement and checks their separate windows.

## Discard stranded task history on an earlier page

Views could record a continuation before its reply timed out. Discard kept the old page,
and the cached page prevented another read on opening. Page now reads the bookmark on
open and recovers a mismatched page when Discard leaves no operation in flight.

The timeline interaction lost the continuation after the watch in all five frames. It
now recovers on Discard, continues to the proof, reopens it and returns through Previous.

## A late Open reply cancelled a manual claim's visit

After leaving Home and returning, a person could claim a task from the watch before
Open replied. Open then cleared the destination on the claim it found by row, or
submitted another claim if the first had already answered. Each press now receives
its own navigation intent on creation. Open leaves an existing claim alone.

The Page tests delay Open until before and after the manual answer, then deliver the
session row. Both cases now visit the session once. Without a manual claim, Home stays put.

## A failed dependency refresh looked successful on the board

The live task used the presence of a commit to label a scan. Work also discarded the
diagnostic when no scan had succeeded. Work now carries the analysis flag and failure
through submission. Views checks for failure first on every surface.

The Work tests exercise a failed first scan and a retained commit. The Views tests compare
both task readings with the draft and repository. The Page regression failed in English
and Chinese before the fix and passed in both afterwards.

## A withdrawn start exposed its tree during cleanup

A kill by name could return `GroupEnded` between a rejected start and completion of the
tree's asynchronous release. Hal kept the tree to retry cleanup and exposed that same entry
to callers. Stream disposal could even begin before Hal heard the rejection.
[The table](../src/Daoris.Hal.Service/Table.cs) now hides the name until acceptance.
An ungrouped start orders the next act on its generated name. Group end and shutdown
still wait for release and can retry it.

The [service test](../tests/Daoris.Hal.Service.Tests/HalServiceTests.cs) holds the program
through a failed group end and checks for `NotFound` before allowing exit. It reproduced
`GroupEnded` before the fix. The ungrouped case queues a kill through the public client
while the withdrawn start is still at the platform. It checks for `NotFound` while the
program still holds up cleanup. All 48 tests passed with
`dotnet test tests/Daoris.Hal.Service.Tests`.

