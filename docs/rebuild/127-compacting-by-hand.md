# 127. Compacting by hand

A conversation makes room by itself when its context is nearly full ([41](41-runtime.md#compaction)). A person often
knows better when that should happen: a part of the work is over, the next one is large, and the agent need not carry
every file it read. *Compact conversation* does it now, however full the context is.

The conversation list keeps the agent and its last reply while the summary is written and after it is read back.
The model that wrote the summary appears with that work. The new request changes the runtime's stored subscription
([record 43](36-microkernel.md#store-compatibility)). Use a fresh home. Older builds over a purged store are unsupported.

## Where it is

- In the panel beside the model ([126](126-context-beside-the-model.md)), next to how much is used.
- In [Context](97-context.md) at the side, under the same reading.
- In the conversation's menu, and in the search as a command.

All of them press the same act, `compact`, which the host offers. The page never works out by itself whether it is
possible.

## Three moments

| Moment | What the person sees |
|---|---|
| Taken up | The button cannot be pressed again. While a turn runs, or the account waits for capacity, the panel says so |
| Under way | *Compacting the conversation*, in the panel, on a line of the conversation and as the state of the agent |
| Over | The same line says what came of it: from how much to how much, nothing to compact, or why it failed |

The panel stays open, so the bar is seen to shrink. The line stands where it was done, after the turn it waited for. It
opens to the summary the agent goes on from. The runs and the turn that wrote it are under that line, not among the
turns of the work.

The transcript does not change. The agent's last words stand as its last words, and nothing becomes unread.

## What happens to the context

The steps, the choice of entries and the summary are those of automatic compaction, in the same [`WindowBudget`](163-context-package.md). Three
things differ when a person asks:

- **No threshold decides.** The recent turns stay whole while what came before them is the larger part, and give way
  where it is not.
- **The agent's last words stay whole** where they fit. The next message often answers a question in them.
- **A window of unknown size is measured against what it holds.** Nothing is refused by that measure.

The request and the person's own words are kept as in an automatic one. A stretch no longer than a summary would be is
left alone.

## When it can be asked

- **At rest**, it begins at once. Where nothing could be shorter it is refused with *Nothing here can be compacted right
  now*, and nothing is started.
- **While a turn runs**, that turn ends first. Compacting comes before the next waiting message. If nothing can be
  compacted by then, the line says so.
- **While the account waits for capacity**, it waits too. A summary may need the same account.
- **After a failure**, the conversation is as it was and the act is there again.
- **Stopped, done or failed** conversations do not offer it. A stopped one can be resumed first. Stopping one lets go of
  what was asked. An ended one has no next turn that would gain from it.
- **After a restart** of Daoris, an ask on record is still carried out.

## The reading afterwards

The provider's count belongs to the run that gave it. After compacting, a new run holds a smaller context and nobody has
counted it. The bar, the panel and the pane then show Daoris's estimate, marked as one, until the next turn brings a
count. A run opened only to write a summary fills a window of its own. Its count is never shown as the agent's.

## Interfaces

- `session.compact@1`, an empty body with the session as subject. `runtime.done@1` answers once
  `context.compact.asked@1` is on record. A refusal with `compact` = `nothing` is the one the window has words for.
- `context.compact.ended@1` closes it: `before` and `after` by Daoris's estimate, `window` where it is known, `failed`
  where it failed.
- [`CompactionView`](../../src/Daoris.Views/CompactionView.cs) is on the conversation's row until its next turn is over,
  and on its line for good. Its stages are `turn`, `limit`, `running`, `done`, `nothing`, `failed` and `stopped`.
- [`ContextGauge`](../../src/Daoris.UI/src/context/window/gauge.tsx): `onCompact` only takes the ask up. `compaction`
  tells how it goes on.
- [`fillingOf`](../../src/Daoris.Page/src/core/context.ts) takes the `CompactionView` as the estimate to use while there
  is no count.

## Where to try it

Run `npm run dev` in `src/Daoris.Page` and open `/assistant.html`. Press the model's name under a conversation. *春季种植日期* compacts at the first
press, and a second press right after finds nothing left. *整理去年的花园笔记* fails the first time on purpose and works
the second. Send a message and press it during the turn to see it wait. The preview's summary is a sample, no model runs.

## Evidence

- [CompactionTests](../../tests/Daoris.Runtime.Tests/CompactionTests.cs), "The person makes room between turns": a failed
  summary costs nothing, the second succeeds, the third is refused, and the next message goes on without a new start.
- [SnapshotTests](../../tests/Daoris.Views.Tests/SnapshotTests.cs), "Room the person asked for": one line from the ask to
  the result, with the question, the unread mark and the reported model left alone.
- [filling.test.ts](../../src/Daoris.Page/filling.test.ts), "a conversation compacted by hand": the press through the
  bridge, a failure and a second try, the lines kept, the same number in the panel and the pane, the ask during a turn,
  and the panel in both languages.

## Not here

- Choosing what to keep or editing the summary first. `CompactionPanel` in the component library can show that, and the
  runtime has no act for it.
- Going back to the full context. The record keeps every entry, so a [new direction](110-where-work-starts.md) from an
  earlier line starts with what stood there.
