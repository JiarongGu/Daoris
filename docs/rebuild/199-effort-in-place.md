# 199. Another effort in the run that is open

A person asks one hard question in a long conversation and wants the model to think harder for it, then goes back. Each of those changes used to close the
maker's program and open another, which read the whole conversation again. That took time and used up the account, twice for one question. Now the program that
waits for the next words takes the other effort itself. This serves goals 1, 4, 5, 6 and 8 in [the purpose](../purpose.md).

It is still [the move the person names](194-directed-move.md): the same press, the same request, the same checks and the same record. Only what happens after the
checks differs.

## When the run is asked

The run that is open is asked where the change leaves all of this as it is:

- the maker, the model, the account and where the program runs,
- whoever is signed in on that account, as far as anybody has read it,
- a conversation that fits, with no limit in the way.

Anything else needs another run anyway and opens one, as before. A turn at work is never touched. The move is refused until it ends, and
[the window](195-live-choice.md) keeps the choice until then.

## What the driver answers

`IEffortRun` in [Driver.cs](../../src/Daoris.Runtime.Protocol/Driver.cs) is optional for a run. What the maker's program has to be told is known to its driver
alone.

| Answer | What the runtime does |
| --- | --- |
| `true` | It records the move with `inPlace`. The run, the count of its context and the queue stay. No turn is spent |
| `false`, or a run without the interface | The same move opens a new run, as before |
| `InvalidOperationException` | The program refused. The person reads the reason, nothing is recorded, and the run stays |
| Any other failure, or no answer within `Policy.Ending` | Nobody knows which effort the program has now. The person reads the reason, nothing is recorded, and the run closes as if it had parked. The next words open it with the effort on record |

No effort (`null`) asks for the program's own default.

Nothing else is sent to the run while it is asked, so words the person sends meanwhile come after the change. A *Stop* does not wait for the answer.

## What follows a change

- **After a finished reply**, or the person's own interrupt, the run goes on waiting for their words.
- **A turn that a failure cut** goes on at once in the same run. So does one that waits for [an outage](41-runtime.md#failures) to pass.
- **Several changes in a row** each reach the run. If it then dies over its first turn and nobody is next in the role, the conversation goes back to the effort
  that last finished a turn, not to the one in between. It opens from the entries, because the program's own copy may be what it died of.
- **A press that is over before the answer comes**, as when the machine slept meanwhile, changes nothing about this. The program works with the effort it took,
  so that is what goes on record.
- **Parking and a restart** keep the effort. The next run gets it from the start, and so do helpers started from then on.

## Where a run has to open

A program that kept its thread can go on from it ([the mark](41-runtime.md#context)). That used to be given up with every move. Now an effort that is *named* goes along with
the mark. A conversation that had parked, or whose driver cannot change an effort in a running program, then opens without reading everything again,
if the driver accepts the mark at the other effort.

Going back to the default without a run to ask still reads the conversation. A start that names no effort would leave a kept thread on the one it had, and nothing would show it.

## How it is told

The line is there at once, *Summer · high → Summer · low*, among the other changes. Nobody is waited for, and the last answer keeps its place. Which effort really
worked is known with the next turn, so the reading of the context names the model alone until then.

`inPlace` in `session.moved` is the only new field. The run's own row, the context's list of runs and the next opening follow it. The turns already done keep the
effort they were asked for.

## What was not chosen

- **A verb or a fact of its own for the effort.** Binding an account, the way back and the line in the conversation would each have needed a second copy.
- **Changing it with the next message.** A refusal would come after the words were sent. The person would not know what answered them.
- **Asking while a turn runs.** Some makers could. What the running turn then works with cannot be told.
- **Keeping the run after a lost answer.** It costs less, but the window could show one effort while another works.

## What it does not do yet

- `next` in a role can name the same model at another effort. The runtime opens a run for that as for any other.
- The refusal is told in the words of the driver or the provider, in their language.
- The [desktop run](203-browser-sign-in.md) exercised Claude, Grok and an ACP extension. The Codex check used an empty ephemeral thread.

## Where it is held

- `StaysOpen` and `AdjustAsync` in [LimitPolicy.cs](../../src/Daoris.Runtime/LimitPolicy.cs) decide whether the run is asked, and ask it. `Adjusted` in
  [Limits.cs](../../src/Daoris.Runtime/Limits.cs) decides what follows. `KeepsThread` on [the move](../../src/Packages/Daoris.Runtime.Facts/Facts.cs) says when the
  mark goes along.
- [The runtime tests](../../tests/Daoris.Runtime.Tests/EffortTests.cs) go through the cases above with a scripted driver.
  [The Views tests](../../tests/Daoris.Views.Tests/StreamTests.cs) hold the line and the voices, and [the host test](../../tests/Daoris.Host.Tests/TakingOverTests.cs)
  presses the row and counts the programs.
