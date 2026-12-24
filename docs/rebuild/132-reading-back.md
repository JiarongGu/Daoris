# 132. Reading back

[114](114-reading-a-reply.md) made one reply quiet to read, and [128](128-work-inside-a-reply.md) showed the work while it
is done. This is about a conversation that has gone on for a while, with several agents in it, read again from
somewhere in the middle. Four things were hard to tell there:

- **Whose words these are.** A brief, a message from another conversation and the note left at a hand-over were drawn as
  if an agent of this conversation had answered with them. Some still had the runtime's own first line on top.
- **Where in a long answer one is.** The question stayed at the top, but an answer of five parts had no way through it,
  and a conversation with a single question had no outline at all.
- **What a turn came to.** The files of a turn slid to the end of the whole conversation when something else was said later.
- **What is worth reading.** Every short answer began with a line that its maker does not share its thoughts, and ended
  with the name of a model that had not changed all day. A line of work opened with a folder, and the name of the file was
  what got cut.

The installed Claude Desktop was read for how it sets the person's words apart, names files and marks parts. Only the
behaviour was taken. Briefs and messages between conversations have no counterpart there.

## Words that were given

`MessageData.given` marks what neither the person nor an agent of this conversation said. It stands in a thin frame as
wide as the text, headed by who sent it and as what: *Brief*, *From another conversation*, *Handed over with this*. A
long one shows its beginning. It can be copied and quoted, but not edited or tried again.

`given.asks` says whether a turn begins at it. A brief or a message from another conversation is something to answer, so
it stays at the top while its answer is read, stands in the outline and is a stop for Alt with the arrows. An answer the
agent waited for, or the note it takes over with, goes on with the same turn.

[entries](../../src/Daoris.Page/src/assistant/entries.ts) reads this from the host's own word for the line. It takes off
the first line that the runtime writes for the agent, because the heading says the same for the person. Told to go on
and nothing more is one thin line.

## The parts of a long answer

- [sections](../../src/Daoris.UI/src/conversation/core/sections.ts) takes the headings the writer gave. One title over
  all of it is not a part, and neither is a line in a code block. An answer still being written has no parts yet.
- The bar at the top names the part being read after the question. Pressing it goes to the beginning of that part.
- The outline lists the parts under the question being read, and only there. It appears from three questions, or for a
  single one whose answer has three parts.
- The bar, the outline and the place a jump leads to agree, because all three use
  [one line](../../src/Daoris.UI/src/conversation/core/follow.ts), right below the bar. Over the last screen it comes down
  to the foot, so that a short last answer has its turn. What was pressed in the outline stays marked until the reader
  moves on.

## A reply that came late

Work that was handed out comes back when it is done, and by then the person may have asked something else. The record
keeps the order in which things happened. What answers what is told on top of it.

A question is answered by what stands below it, until a turn begins with replies. Such a turn answers whatever the
parts were handed out for. [story](../../src/Daoris.UI/src/conversation/core/story.ts) works that out once for a list of
entries, and the bar, the outline, the parts of an answer and the folding all read it from there.

| Where | What it says |
|---|---|
| Over the reply | *Back to an earlier question*, with the question. A press goes to it |
| Where the first answer ended | *Later answer*, on the line that ends the turn. In a narrow column it is the arrow alone, so the line does not break under someone who is reading |
| The bar at the top | The question that is really being answered, with its own number |
| The outline | The late answer under its question, with its beginning, and its parts under it while it is read |
| Up and down | Questions and late answers are stops alike, in the order of the record. Going up undoes going down |
| The line of the reply | The name of the part it answers. Opened, it leads to the card of that part, and the card to the reply |

Replies that open a turn together name every question they go back to. A part the person handed out themselves is
named instead of the question it happened to stand under. One that is read in the middle of a turn changes nothing,
since the turn is for the question it began with.

`Given.answers` is the only source. [sources](../../src/Daoris.Page/src/assistant/sources.ts) fills it from what the host
records: the task a result belongs to, and the number a question to a colleague and its answer share. A part that ended
without a result comes back with its name and place only, and counts when a single part has both. Otherwise the reply
says that nobody can tell, and then the bar, the outline and the way between them stay empty rather than name the
question above. The same holds for a part that brought a second result after something else was asked, and for one whose
card is among the lines that are not here yet.

## A passage that was quoted

A quoted passage is sent as lines that begin with `>`, and that is all the host keeps. The page takes it out of the words
again and draws it as a quote. It leads back to its place when exactly one line here says the same letters. With earlier
lines not loaded, or with only a few letters, it is shown without a press. A press stops at the very words. Saying the
message another way keeps the passage above it.

[Orca](../entries/orca-index.md) (`3e8ba6e3bf3`) was read for the same question. Its cards gather answers by the
number of the message, and its strip over a reply can be pressed only when it has that number. The rule was taken, not
the code.

## Less to read past

| What | Now |
|---|---|
| A thought its maker keeps to itself | Told only of a turn that is over and shows nothing else |
| The model that ran | On the line that ends a turn when it differs from the turn before. Otherwise under the pointer |
| A file in a line of work | Its name first, then its folder in grey, which gives way first. Copied, it is still the whole path |
| A successful change, opened | The patch. The tool's own receipt under it said the same in worse words |
| The files of a turn | At the end of the turn that made them, wherever the conversation went after |
| Numbered lists | They have their numbers again. A reset had taken them away inside a conversation |
| Chinese in code | A face with even widths for Chinese follows the code face, instead of whatever the system picks |

## Not here

- Whether a written file is new or replaced another. The host's patch for a write does not say, so the line
  says *Wrote* for both.
- Parts of an answer without headings. Guessing them from bold lines would be wrong too often.
- The task of a reply whose part ended without a result. The host does not name it on that line.
- The files of a late answer by its question. The column of outputs still counts them with the question above.

## Evidence

[reading.test](../../src/Daoris.Page/reading.test.ts) has ten cases for this, each seen to fail first: the given words in
the component and in the page's mapping, going on in the same turn, thoughts kept back, names before folders, the model
where it changes, the place of the files (two), the parts of an answer and the line being read. The component gallery has
it under conversation: **长问答** has a switch between asking oneself and being given the work from elsewhere, and
**消息与推理** has the frames alone. Late replies and quoted passages have ten more cases there and four in
[relay.test](../../src/Daoris.Page/relay.test.ts), each seen to fail first, and the switch of **长问答** has them as
**回信晚到**. Both were looked at in a browser without a window, wide and narrow, light and dark.
In the assembled desktop a Markdown table in a saved answer opened the checklist on the right.
The reader showed the actual file and the conversation kept its place when the reader closed.
