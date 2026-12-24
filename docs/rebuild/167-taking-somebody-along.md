# 167. Taking somebody along

A person works at a project with an agent for a while and comes to like how that one goes about things. Until now they could only leave them
there. A [companion](151-companions.md) could be chosen again at [the start](159-who-to-talk-to.md), if the person thought of it and cleared
the project first. An agent that had only a role was nobody afterwards. Now the conversation itself leads on, to the same one, alone and in no
project. This serves goals 1, 4, 5 and 6 in [the purpose](../purpose.md).

## From a conversation

*More*, beside the title of a conversation or of a task somebody has, offers one of two lines for whoever is there:

- **Talk with Wren alone**, for a companion. One press opens the assistant's start with Wren chosen, in the role they had here and with no
  project or folder. The person writes the first words and sends them. In a [chat of several](152-several-in-one-chat.md) each companion has
  their own line.
- **Keep as a companion**, for an agent that has only a role. A small window asks for a name and for what they are like. *Keep and talk
  alone* saves them and goes on as above. *Only keep* saves them and stays.

Nothing is offered for a companion the person is already alone with in no project, or for one who was taken out of the settings.
The conversation they come from is not touched. Its work goes on, and what is typed in its box stays there.

## What goes along

| | |
|---|---|
| Goes along | The name, the habits and the picture, and what they learned [for themselves](151-companions.md) |
| Goes along as a choice | The role they had. It can be changed beside Send, and what it may do is what that role may do outside the project |
| Stays | The project's rules and folder, its settings for the role, its permissions, what was said and done, the work in hand |

A role that only the project's settings know has nothing but the defaults elsewhere, so its instructions stay behind as well.

## What becomes a habit

The person writes the habits, and nothing is turned into one unasked. The window has two things to take from the time together:

- **What was learned here.** Lines the role learned in this very conversation are listed, each with *Add to habits*. A project's
  rules are never among them, and neither is what the role had learned before.
- **A draft.** *Draft from this conversation* has an agent read the latest messages and write down who this is. It works as a
  [drafted role](111-drafting-a-role.md) does: an ordinary conversation in an empty folder, given those lines and nothing else of the project,
  asked to leave out facts, names, rules, permissions and one-time wishes. It goes to the archive once it has been used. The one who
  was met is not asked and not interrupted. The draft fills an empty field. Where the person has written something, it waits for their press.

At most 40 messages are read, each cut at 800 characters, out of what the page has loaded. The button names the agent that reads them. On a task's own page the
messages are not loaded, so no draft is offered there. The conversation itself has it.

What was typed stays when the window is closed, also over a restart of Daoris.

## The way back

The new conversation and the old one lead to each other as [branches](92-branches.md) do: *From “…”* under the box before it starts, then the
button with their number in the header, `Alt+Up`, the overview beside the page, and a line in the menu of the message where the person left. The record
holds it, so a restart changes nothing.

`home start` takes the conversation as `met`. The request to the runtime says `from` with `alone`, and the start's
[BranchPoint](../../src/Packages/Daoris.Runtime.Facts/Facts.cs) is marked `Alone`: no lines are copied, and the folder, the project, the role and the companion are the start's own, as in
any new conversation. Whoever reads the old conversation's record does not find the new words in it. The agent is told nothing of where it was met.

The way back belongs to the companion the start was opened for. Others can be asked to join. Choosing somebody else, a role or the team drops it, and so does sending.

A companion that was kept has one more key in their entry, the conversation they were met in:

```json
"companions": {
  "5be0c7d4": { "name": "Fern", "instructions": "Puts the date first.", "met": "session/80" }
}
```

By it the conversation knows them. It then offers to talk with Fern instead of keeping the same one twice. The key can be left out, and an
older build refuses it, as it does `avatar`.

## Saving from any page

`editor.befriend(companion)` in [the settings](../../src/Daoris.Page/src/core/settings.ts) writes one companion into the person's own file from any page. It
reads that file first, whatever scope Settings is showing, and leaves an editor that is open there alone. Where the file changed meanwhile it
writes on the new one. The id is settled before the first try, so pressing again after an answer that was lost makes nobody twice.
It gives back why it could not save, in words, or nothing.

## What was not chosen

- **A copy of the conversation in the assistant.** That is a branch, and exists. It takes the project's words along, which is what this leaves behind.
- **A profile made from everything the agent was told.** Rules of a project and permissions would turn into character, and follow into places they were
  never meant for.
- **A store of its own for people who were met.** The companions of the settings already go everywhere.
- **Turning the old conversation into the companion's.** Its record says who did the work then.
- **Asking the agent itself to write its habits.** It would put a turn into work that is going on.

## Where it is held

[along](../../src/Daoris.Page/src/core/along.ts) says who can be taken and does the keeping, [the window](../../src/Daoris.Page/src/organisms/along.tsx) draws it, and
[Branch](../../src/Daoris.Runtime/Branch.cs) opens a conversation that takes nothing along.

[The host test](../../tests/Daoris.Host.Tests/AlongTests.cs) looks at what the agent in the new conversation is given, restarts, and goes both ways.
[The page test](../../src/Daoris.Page/along.test.ts) has the choice, the lost answer, the refusal and the draft. The gallery has `along`, `keep` and `start-along`.
