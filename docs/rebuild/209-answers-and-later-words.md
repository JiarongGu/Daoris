# 209. Answers without a change, and words that come later

A person asks for something that reaches several projects. One of them only has to answer a question.
While the result is being read the person adds a line. A limit moves the writer to another maker halfway.
One project declares no checks, and one has no repository at all. Each of these lost something on the way
back. This exercises goals 1, 3, 4, 5, 7 and 8 of [the purpose](../purpose.md).

## An answer is a result

A part sent to another repository looked, found nothing to change and handed back its answer. Delivery
reported that its branch had no commit, and the lead was told that instead of the answer.

[IncompleteAsync](../../src/Daoris.Delivery/Requirements.cs) now ends such a submission as `unchanged`:
nothing on the branch, and nothing left beside it. [Decided](../../src/Daoris.Work/Team.cs) returns the task as
done with what the writer handed back. Its words are kept for every task in a repository, where before only a
part's were. A writer that changed nothing and said nothing still leaves the task waiting, with that reason.
Work left uncommitted or on another branch goes back to its writer as before. A file the writer names in
`hand_back` is part of the answer, so it is not told to commit it. Only an exact name counts.

The project's checks do not run on an answer. They are declared for a change to its line, and there is none.
Its lead, or the person, reads the answer. A repository that wants answers read has no way to say so yet.

## A reader judges by the request as it stands

The window promised that whoever checks the work later reads an added note. A reader already at work never
got it, and could pass a result that ignored it.

Words the person adds during a reading now start that reading again on the same result.
[Reread](../../src/Daoris.Work/Team.cs) does this for both kinds of work.

- Plain work gets a new claim and a new reader. The earlier reader is stopped, and its verdict no longer counts.
  The history says that [the request changed](222-current-result.md#a-reading-that-was-let-go), not that the reader failed.
- A project's check lets go and the same commit is submitted again with the words in its request. Programs that
  finished on that commit are not run again. A submission that has not gone out yet simply goes out with the words.
- A check made only of programs goes on. Programs do not read the request.
- The writer is not started. If the new reader asks for a fix, the writer goes on with the words and the
  findings. It never had those words, so this does not use up the one revision a role may be allowed.

Changing the request still stops the check and starts the writer, as it did. A landing that was already under way
stands: the note is then on a finished task. A press to land that is interrupted by added words ends ready to
land again, for another press, unless the project lands by itself.

## Everyone who wrote it

A reader of plain work avoided the last writer alone, and of that session only the maker it ended on. A
draft begun by one maker and finished by another could be read by the first and shown as independent.

The reader now avoids [every session that wrote on the task](../../src/Daoris.Work/Dispatch.cs), as a project's
reader did, and [every maker each session worked on](../../src/Daoris.Runtime/RunPlan.cs), the latest first. When
every ready maker took part, or one is unknown, a separate session still reads and the reading is marked. For
plain work the window shows that beside the verdict, where it used to be folded away.

## What waiting to land means

A project that declares neither checks nor a landing command was told its change was ready to land. Nothing
had checked it, and nothing could land it. Daoris adds no default check and merges nothing by itself: both stay the
project's choice. [Standing](../../src/Daoris.Views/Standing.cs) says which of the four cases it is, whether
the change was checked and whether Daoris or the person merges it. The task's history says that an unchecked
change is unchecked. A press that finds no landing command says so. With landing off and no command, the missing
command is the reason shown, since a press cannot help there.

## Looking things up

The starter `lead`, `builder` and `reviewer` now have `record`, with an instruction to look up what was decided
before and check it for later changes. The lead also has `board`, since it can `wait` on other requests
and needs their ids. A reader still sees of the work it checks the request alone. A role a person already
keeps in their own settings is theirs and does not change.

## A project without a repository

- `board` takes a workspace, or one of its rooms, in place of a repository. An agent that names nothing gets its own
  project's board, and is refused another's. The person who names nothing gets all work with no repository.
- `wait` takes other requests of the same workspace. Its rooms share that board.
- `retrospective` takes a settled plain task, or an interval of a workspace or room. It reads through `record` in a
  room of its own. The proposal goes to a writer who puts it into effect as lessons through `learn`, because
  a project without documents goes by its lessons. That writer's result is read like any other.

## Evidence

The tests ran against the in-memory kernel with scripted agents. No live account and no desktop window was used.

- [AcrossTests](../../tests/Daoris.Work.Tests/AcrossTests.cs): the answer reaching the lead, the silent writer, both kinds of
  second reading with a restart between, programs left running, and the avoided writers. The tests for added words
  failed before the change.
- [PlaceTests](../../tests/Daoris.Work.Tests/PlaceTests.cs): boards, waits and retrospectives by workspace, with
  refusals from another place.
- `A_reading_avoids_every_maker_its_writer_worked_on_and_not_only_the_last` in
  [LimitTests](../../tests/Daoris.Runtime.Tests/LimitTests.cs) fails when only the last maker counts.
- [DeliveryTests](../../tests/Daoris.Delivery.Tests/DeliveryTests.cs) and the
  [view tests](../../tests/Daoris.Views.Tests/DeliveryTests.cs) cover the `unchanged` outcome, handed-back files, the press
  without a command and the four ways of waiting to land.

## Not covered

- No run with real makers has shown that a writer hands back an answer without committing, or that a proposal ends as a lesson.
- The window has no form for a board or an interval of a workspace. A settled task offers its retrospective there.
