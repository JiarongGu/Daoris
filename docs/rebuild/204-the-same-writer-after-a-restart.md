# 204. The same writer after a restart

An agent is an hour into a notice. It has read the files, the person has picked a lighter effort and told it to move the time by half an hour, and it has asked a
colleague who should open the event. Then the person closes Daoris and goes to lunch. A conversation the person had opened directly went on after that where it
was. The same agent on a task did not. It was thrown away and another one began from the request. This note lets it go on. It serves goals 2, 5, 6 and 8 in
[the purpose](../purpose.md).

## What was wrong

On 24 December 2026 two host tests closed Daoris over a task and opened it again. The makers in them are scripted. Everything between them is the product.

| What the writer had | What was there after opening again |
|---|---|
| Its conversation and the maker's own thread | A new session that began with the request and no thread |
| The effort the person had picked | The effort of its role |
| A question to a colleague | The answer reached nobody. The new writer had to come to the question by itself |
| A third closing in a row | No writer. The task waited for the person |

Nobody had decided against going on. [Note 68](68-unfinished.md) had already kept the writer that waits quietly for the person, because Copies keeps the
room and Work keeps the claim while Daoris is closed. Both are just as true of a writer at work.

## What happens now

The runtime recovers a task's writer [the way it recovers any conversation](41-runtime.md#failures). There is no second way for tasks.

| When Daoris closed, the writer | After opening |
|---|---|
| was in a turn | It gets one `continue` in the same session, folder and thread, with the model and effort it had |
| had asked a colleague or started a helper | It still waits. The answer comes to it once |
| waited for the person, after a failure or their interrupt too | It still waits, and no turn is spent |
| waited for an account's limit | It still waits for the same time |
| had handed back | The result goes to its reader |
| had been told to stop or pause | Work asks again as it opens, and the writer stops |

It also no longer matters how often Daoris closes. Each time ends one turn and costs one `continue`.

A **reader** still ends with its lease, and so does a retrospective, which only reads. An interrupted reading proves nothing, so Work asks for another. That is the one
case left in which Work [starts a replacement](49-layer-5.md#plain-work), at most twice in a row.

### Words nobody can account for

Words said in the middle of a turn are on the record before the maker says that it has them. If Daoris closes in between, nobody can tell. In a conversation the
person sees *Delivery unconfirmed* and [can say them again](41-runtime.md#mid-turn-offers). On a task nobody may be looking, and the reader will judge the result by those words. So the
`continue` of a task's writer carries them with their files. It says that it is not known whether they arrived, and that they are not to be acted on twice.

### Acts that were cut

Whatever was under way outside the conversation is [marked there as unknown](104-recovery.md), as in any conversation. The writer reads that mark before its next step.

## What this took away

A replacement used to look up in the lost session whether an agent had handed the work on, and to whom. The hand-over now stays in the session it was made in, with the
agent that took it. `previous` on a start and on `session.requested@1` is gone, with the code that read it. A role that changes while Daoris is closed decides who takes new
work. Work under way stays with the agent that has it, as it does when a role changes while Daoris is open. No build reads a record
[an earlier one wrote](../decisions/D2.md).

## What was not chosen

- **Giving the new writer more**: the thread, the effort, the open questions. Each would have been a copy of something the old session still holds, and the next thing
  it knew would have been missing again.
- **Letting Work revive the session.** Work opens last, so a writer would wait for it. Runtime has everything it needs, and it is what recovers every other session.
- **Keeping a bound on interruptions.** Closing Daoris is the person's own act. It says nothing about the work, so it cannot use up a number of attempts.
- **Going on with a reading.** Its verdict rests on one clean run.

This narrows [D45](../decisions/D45.md) and extends [D53](../decisions/D53.md). A lease that may have passed to somebody else is still not revived. Here it cannot have:
nobody gives out a room while Daoris is closed, and only Work gives one out afterwards.

## What it does not do yet

- **A press on Interrupt that had not taken effect when Daoris closed** is refused after opening, and the turn goes on. The gap is as long as the maker takes to stop, five
  seconds at most. A press on Stop is on the record at once.
- **A turn that ended just before its end was on the record** gets one `continue` it did not need. The record cannot show the difference.
- **Work that brings Daoris down by itself** goes on after each opening. The person can stop the task. Before, it stopped by itself at the third loss.
- The makers in these tests are scripted. A run with real accounts in the desktop is still to be made.

## Where it is held

- [Recovery.cs](../../src/Daoris.Runtime/Recovery.cs) decides who goes on. `ContinueIfNeeded` in [Machine.cs](../../src/Daoris.Runtime/Machine.cs) writes the one `continue`.
- [RestartTests](../../tests/Daoris.Runtime.Tests/RestartTests.cs) cuts one conversation after every commit it wrote, as a conversation and as a task's writer. It has files, words in the middle of
  a turn, another effort, a colleague's question and its answer. Each time it goes on, takes more words, and nothing is lost, repeated or asked twice.
- [LeasedTests](../../tests/Daoris.Runtime.Tests/LeasedTests.cs) hold who keeps the folder, what a waiting writer still waits for, and the unconfirmed words.
- [ReopeningTests](../../tests/Daoris.Host.Tests/ReopeningTests.cs) close and open the whole host: five times over one writer until its reader passes the result, over a question to a
  colleague, and right after a press on Stop.
