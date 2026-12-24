# 97. What an agent works from

A person opens a conversation and wants to know what the agent has in front of it, whether that is still right, and what
the next agent will know. Before this note the answer was spread over two nested folds in the header (raw evidence, then
a list of entries by kind), the task's page (lessons, files) and Settings (instructions). None said where a part came
from or how to change it.

## One place

**Context** is the first reading of the pane beside a conversation. The line at the foot of the conversation opens it and
says in a few words what came along: files, lessons, and lessons recorded since the agent started. How full the window is
stands [beside the model](126-context-beside-the-model.md) on the same line. The pane has one column. What can be added comes first, then
the parts in the order a person asks:

| Part | What it shows | Where it is put right |
|---|---|---|
| The request | The brief, files by version, later changes, and the exact text sent | The task |
| How this role works | The instructions as this agent has them, the scope that set them, and the setting's text today where it differs | Settings, at that role and scope |
| Learned from earlier work | Each lesson given, as it stands now, then those recorded since | Under the lesson: correct or withdraw |
| Said along the way | The person's words, colleagues' words and answers, queued ones included | A new word |
| The work so far | The agent's own entries by kind, and where room was made | Read only |
| Models that worked here | Which worked here, how much each was given, the note from the one before, and what the next will get | [Go on with another model](173-another-model.md) |
| Session evidence | Receipts, ids, hashes and tiers, as before | Read only |

## Adding something

One form adds or corrects. The person chooses where it belongs, and each choice is an act the window already had:

- **For this agent** sends a message. Said to a task's writer, it stays with the task.
- **Change the task** redirects the task, so it reaches the agent at work and whoever takes the task up later.
- **Project background** and **Role practice** record a lesson. A reason can be added. A conversation without a task offers both too,
  and the lesson names the conversation as its source.

The menu beside the message box leads to the same form with what is typed there ([225](225-where-words-belong.md)). The form says whom the
words reach and from when. Only what the session and task offer is listed. The words wait in the store while the pane is closed.

## Two ways to hand over

They differ, and the pane says so. An agent that takes over **in this conversation** gets this same context: the runtime
keeps the instructions pinned (`Preparation.cs`), so a changed setting does not reach it. Nor does a changed lesson, except in a
conversation without a task, where the person's next words bring what holds now ([note 61](61-learning.md#a-conversation-without-a-task))
and the pane then shows those. An agent that starts
the task **afresh** gets the request with its changes and files, the role's settings and the lessons in force at that
moment, and does not see the conversation.

## Where it comes from

Nothing new is stored. The brief, files, notes and lessons are already on the task's row, and the lessons given on the
session's `Requested` fact. `session.window@1` already held runs and trims, which the window dropped.
[`Context.cs`](../../src/Daoris.Views/Context.cs) projects them. Any other host reads the same reply
([note 163](163-context-package.md)):

- `part` says why an entry is there, so the page never reads an entry's kind.
- `own` is the instructions without the lessons that close them.
- `handed` marks the continue that carries the note of the agent before.
- `measured` is the provider's own count, also after its program has ended. `fill` stays Daoris's estimate.
- `window` is the whole window and `limit` what is left of it once room is kept for the answer. `compactAt` is where room is made
  by itself, while the session is held. The person can make it sooner under the reading ([127](127-compacting-by-hand.md)).
- `lessons` is the guidance the agent goes by: what it was opened with, or what came since with the person's words.
- `runs` and `cuts` say how much each agent was opened with and what was left out.

The pane asks for the window while it is open, again when the session's row changes. There is no timer. The setting's
source is a `config.read` of the session's narrowest scope, asked again when the settings row changes.

## Limits

- The task's row carries its three latest notes. The pane points to the task's history for older changes.
- Entries carry no time in `session.window@1`, so words are in order without a clock. The transcript has the times.
- A helper takes its instructions from the agent that started it, lessons included, so they are shown whole.
- `gen/views.ts` was edited by hand to match the C# records. Regenerate it when the parts are merged.
