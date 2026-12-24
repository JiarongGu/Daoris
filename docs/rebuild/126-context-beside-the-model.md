# 126. Context beside the model

A person at work wants to know how much further an agent can go before it has to forget something, and what is taking the
room. The answer stood in the pane at the side, among everything else about the agent, and as a ring inside the message
box. A conversation that had ended has no message box, so it had no ring either.

## One line, with or without a box

The line under the message box holds where the conversation works, what its agent was given, and a small bar with a
percentage. Beside the bar stands the model, where it can also be [changed](195-live-choice.md). A conversation that has
ended has the model's name in the bar itself. The line belongs to the conversation and not to the box, so it stays when the
conversation has ended. While a [new direction](110-where-work-starts.md) is being written, that box has its own line.

Pressing the bar opens a panel upward:

1. How much is used, of how much, as one bar.
2. Who counted it, whether the parts are estimates, and where room is made by itself.
3. A line for each reported category, with its size and share. In the conversation estimates, a line opens
   to show its largest entries. The reader can reveal the rest in groups and read longer entries in place.
4. What is kept for the answer, and what is left.
5. What is in there without a count.
6. Room made earlier, and what the account may still use.
7. The way to the whole of it in [Context](97-context.md), where it is read, corrected and added to, and beside it
   *Compact conversation* with what became of it ([127](127-compacting-by-hand.md)).

The head and the foot stay in place while the lines scroll. The panel is never wider than the window, and on a narrow one
the model's name is shortened first.

## Three kinds of figures

They are never made to agree, because they do not measure the same thing.

- **Counted by the provider.** The total, where the provider reports one. The conversation's own lines carry the last
  reading, so it is there after the end and costs no request. A reading belongs to the run that gave it. Once another
  agent has opened, the one before it no longer counts, and until the new one reports there is *No reading yet*. While
  [the next model](173-another-model.md) is still asked to take over, the line has no reading at all. A
  [change of effort](202-changing-effort.md) keeps the model and its reading. In a chat of several the reading is that
  of the one the words are for. After
  the person had the conversation compacted, Daoris's estimate stands there instead.
- **Estimated by Daoris.** Each kind of conversation entry, and the total where nobody counted. The estimates
  stand apart when the program [reports a breakdown](131-context-details.md). What the provider counted beyond
  the parts is its own line. Where the parts come to more than the count, the bar keeps the count's length.
- **The account's allowance.** It limits the account and not the window, so it stands apart, in words and without a bar.
  A period that has reset since it was read has no figure.

The program can report a size for a group of tools or skills while leaving individual sizes unknown.
Tools loaded only on demand appear separately. They take no room yet.

## Where it comes from

[`fillingOf`](../../src/Daoris.Page/src/core/context.ts) joins the last reading on the rows with the reply to
`session.context@1`, which is asked for only while the panel is open and again when the conversation moves. The pane at
the side uses the same function, so both say the same number.

`session.window@1` gained two fields here, and [more about the agent](192-model-window.md#what-a-session-can-show) later. `window` is the whole window, since `limit` leaves out what is kept for the answer.
`compactAt` comes from the same [`WindowBudget.CompactAt`](163-context-package.md) that the runtime checks before the next input. With no active budget
the reply omits it. The display never infers a threshold from the model name or the account.

## Keyboard

Opening moves the focus to the panel's title. Escape, or a press outside, closes it, and Escape returns the focus to the
name. Tab past the last control closes it and goes on. A kind that opens is a button that says whether it is open.
From the title, arrows, Page Up, Page Down, Home and End scroll the list. Showing more moves focus to the first
new entry. The compact button keeps focus through the request so its result can be read without finding it again.

## The components

[`ContextGauge`](../../src/Daoris.UI/src/context/window/gauge.tsx) takes `usage` for what is known at once and `detail`
for what is fetched on opening. It knows no provider. `ContextUsage.total` is a count from elsewhere, and
`ContextUsage.uncounted` names what has none. `FootLine` in the prompt components is the line by itself.
`contextEnglish` holds the English words.

## Not here

- The size of what the program brought along. No provider reports it apart.
- The ring in the prompt components (`ContextMeter`) is still there for a host that wants it in the bar. The window no
  longer uses it.

## Evidence

One case in [filling.test.ts](../../src/Daoris.Page/filling.test.ts) covers a conversation that has ended after one agent
took over from another, in both languages: the reading beside the model, no reading borrowed from the agent before, and
in the panel the count, the parts, the rest, the room kept and left, and what has no count. The sample **ContextGauge** in
the context components shows every state, with and without a message box. The preview reads each conversation's own
messages and tool results. Its sample model counts one character as one token. The desktop uses the provider's reading
when present. [CompactionTests](../../tests/Daoris.Runtime.Tests/CompactionTests.cs) checks the full window, the input
limit and the threshold on a turn without a fresh reading.
