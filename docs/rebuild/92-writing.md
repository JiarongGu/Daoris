# 92. Writing to agents

A person writes to Daoris in many places: a new request, a message to one agent, an answer to a question, a change to a
task under way. Each used to have its own box, with its own keys, its own way of taking files and its own row of
buttons. The words were lost when the desktop closed, a file dropped beside the box opened in place of the window, and
answering one sentence of a long reply meant retyping it. A message sent while an agent worked could no longer be
changed or taken back, a screenshot could not be sent at all, and a request whose answer was lost with the window could
be sent twice.

Now one kind of box serves them all, over one set of drafts. It takes the shape of the message boxes people know from
Claude Desktop and ChatGPT: one quiet frame with the words, what goes with them, and a single line of tools that ends in
the button that sends. The frame alone shows the focus. The pages use the composer of the
[component library](105-desktop.md). What [waits for an answer](107-waiting.md) and one member of a team have the same box in a
smaller frame. A small editor of the page's own is left in the forms of a task's acts.

## What it does

- **Keys.** Enter sends and Shift+Enter makes a line. The expand button gives long words more room. In the small editor
  Enter then makes a line and Ctrl+Enter sends, and the hint beside its tools names the keys that apply. An input
  method keeps its own Enter, and a held key never sends twice. Shift+Esc returns to the page's box from anywhere on it.
- **Answering a passage.** Text selected in a conversation or on a task's page can be answered: a button beside the
  selection, or Ctrl+Shift+Q, puts the passage above the words with the name of whoever said it. The keys do the same for
  what is selected in the column beside the page. The passage goes to the agent as a Markdown quotation, so every maker's agent reads it without a format of its own.
- **Files.** They can be picked, pasted, or dropped anywhere on the page. Each stands as a chip that opens to show its
  text, and goes with its cross or the Delete key. A pasted passage longer than 3,000 characters or 40 lines joins as a
  file, and one press moves it into the words. Text copied from an office program arrives as text, not as the picture
  beside it. A file of any other kind goes [as it is](103-materials.md). One that cannot be read is named and never sent.
- **Pictures.** A screenshot is pasted, dropped or picked like any file, and its chip shows it. The agent sees the
  picture itself where its maker takes pictures, and always finds the file in its folder. One too large for a model is
  also drawn smaller for it. In the conversation the pictures stand under the message they came with.
- **While an agent works.** The same box adds to its turn, and Interrupt stands beside Send. A live permission takes the
  place of the editor, except under someone who is typing: there it stands above. When it is settled the words and the
  focus come back.
- **Waiting messages.** What the agent has not taken up yet stands above the box, oldest first. Until it does, the
  person can change a message where it stands, have it read next, have it read now by interrupting the current work, or
  take it back into the editor. If the agent starts on a message while it is being changed, the changed words move to
  the editor and the page says so. The conversation marks a changed message, and one taken back never reaches the agent.
- **Drafts.** Each place keeps its own, and the list marks the entries that have one. A waiting message half changed and
  a reason half given on a card are drafts too. They survive a look elsewhere, a host that starts again and a closed
  window, kept in the desktop's own browser storage. A file that is not sent as text stays with Daoris, and the draft
  names it. Where not everything fits, the words come first and the largest text gives way and is asked for again by name.
- **Who hears it can change.** A task's box turns to an agent's question, an agent hands over, or a conversation stops
  taking messages. The box a person is typing in stays until they go on to something else. It sends nothing meanwhile
  and says why. Words written for the task are then named beside the question. The independent components carry them over
  with one press. A box never disappears with words in it unless they are named where it stood.
- **A card that ends.** A reason half written when a card runs out of time, or is answered elsewhere, goes to the box of
  the conversation that asked. A reason the agent has heard is not repeated.
- **Whether it arrived.** If the window closes before a message, a request or a change to a task is answered, the next
  window asks what became of it. Its place sends nothing until that is known. What arrived leaves the editor, with a
  link to the task or conversation it opened. What never left stays in the editor, and the page says it was not sent.
  Words typed after the message are the next message, in the new window as well. A new direction is asked about the same way.
- **Failures.** Refused words stay in the editor. If the person had already typed on, the refusal shows the first ones
  and puts them back in front with one press. They stay there through later messages and a restart until the person takes
  them back or lets them go. An answer that never came offers the retry and the discard it always had.

A new request and a conversation with one agent share the editor on Home, so the words, the files and the caret stay
where they are when the person changes their mind about how to hand them over. Role, folder and repository stand under it.

## How it is built

`useDraft` ([molecules/answering.tsx](../../src/Daoris.Page/src/molecules/answering.tsx)) gives the library's composer the words, files
and passages of a draft and takes back every change. The box of a page, the start of new work, a new direction and an answer in a list all
use it, and [core/page-box.ts](../../src/Daoris.Page/src/core/page-box.ts) brings it what is dropped or selected elsewhere on
the page. `Editor` ([molecules/editor.tsx](../../src/Daoris.Page/src/molecules/editor.tsx)) is the small one. Both write the
same drafts, so words begun in one go on in the other.

Everything a person writes stays in `Actions`' drafts. `worded` turns a draft into what is sent, for a message, an
opening and a change alike. [core/drafts.ts](../../src/Daoris.Page/src/core/drafts.ts) keeps the drafts of Home,
conversations, new directions, tasks, waiting messages and cards, and the form that
[hands work on](206-going-on-tomorrow.md). Any other form's draft or a setting belongs to the reading it was opened on, so
it ends with the window. Nothing here polls: the page learns what became of a message from its reply
and from the watch.

**A press knows its box.** An `Operation` names the draft its words came from (`box`), which for a new direction is not
the row it is pressed on. It also holds what was sent, so the page can tell that from what the person added or wrote
afresh. Once a press has failed and its box no longer shows the words, the press is their only copy (`displaced`).
Nothing but `takeBack`, `dismiss`, `discard` or sending the same words again releases it. The key written down before a press leaves
carries the box and the words, and marks each file by its place, or a text by its length. Both are kept with the draft.

**A missing card is no ending.** A host that starts again publishes an empty list of cards before it offers them again,
so `reconcile` never drops a reason because its card is absent. The card's receipt says that it ended.

**Whose hands are on the box.** [core/typing.ts](../../src/Daoris.Page/src/core/typing.ts) says whether the person is
typing in a place's box. The conversation, the task and the independent components ask it before anything takes that box.

**One key for each press.** A press carries an `operationId`, which is the kernel message's key, and the kernel returns
the first message for a key it already holds. The page writes the key down before the press leaves, and removes it with
the answer. A new window sends the same key with `rejoin`. The host then joins the work if it is still under way or
looks the key up in the record, and answers `unsent` when neither knows it. A press with `rejoin` never sends anything,
so asking is always safe.

**The queue is settled in the runtime.** `session.revise@1`, `session.unsay@1` and `session.advance@1` go through the
session's own inbox, the one that hands messages to the agent. A message is therefore either changed or already with the
agent, never both. Each is recorded as a fact of its own (`context.revised@1`, `context.unsaid@1`,
`context.advanced@1`), so the record still holds what was said first. Only the person's own messages can be changed, and
each waiting message lists what can be done with it, so the page decides nothing. A message already offered to a running
turn cannot be changed. One that is only for the agent [goes by its sender](223-words-for-the-person.md).

**Pictures are files.** They are kept and reach an agent as [every file](103-materials.md) does. The host checks a picture
by its first bytes. Each driver hands pictures over in its maker's form:
image blocks for Claude, `localImage` for Codex, and ACP image blocks for Grok when the agent says it takes them. A
picture whose file has gone does not hold up the turn.

Sending stays pessimistic. The words leave the editor when the host accepts them, not when the key is pressed, because
an uncertain send must never look delivered.

## Checks

[drafts.test.ts](../../src/Daoris.Page/src/core/drafts.test.ts) covers restarts, full storage, a press left
unanswered that arrived, was refused or never left, a card that ends under a reason, pictures and long pastes.
[queue.test.ts](../../src/Daoris.Page/src/core/queue.test.ts) covers changing, taking back and reordering messages. [window.test.ts](../../src/Daoris.Page/window.test.ts) sends a passage and a file from Home, a conversation
and a task, brings refused words back, and keeps the box of a conversation that stopped while it holds words. The gallery's `refused` and `ask` stills quote a passage, drop a file and send
with the keyboard.
