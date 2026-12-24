# 96. The team at work, as one person reads it

A person gives a wish to the team and goes on with their day. When they look back
they want four answers before anything else: who is at it now, what holds it up,
who wants to ask them something, and where they can step in or change direction.
The task page had all of the facts, spread over a status line, a list of entries,
a list of blockers and folds. The answers had to be put together by the reader.

The rows from the host already carry them. This note says how the page reads
them. It adds no state of its own and works the same for a task in a repository
and for one that only has words.

## The task page

- The heading stays while the rest scrolls. It says where the task stands, since
  when and until when, how many parts succeeded and how the team stands in
  numbers, with the acts beside it. Stopped and abandoned parts stay in the
  total. A stopped reading drops its live mark. If a verdict follows it takes
  the same line. A permission shows the decision beside the person's choice,
  since the gate can refuse even after the person agreed.
- What needs the person comes first. A question, a permission or a decision can
  be answered where it stands, with the finding or the result it is about. After
  one is settled the focus goes to the next. Alt+Up and Alt+Down step between
  them.
- **Who is on it** lists the agents of the task in one order: waiting for the
  person, at work, held up, finished. A line names the agent and what it is there
  for, and opens its conversation. Finished agents wait in a fold. Whoever works
  on a part [stands on the line of that part](149-following-what-you-gave-away.md),
  and the people in the heading open the list of everyone. [106](106-members.md) adds whose hands the task went
  through.
- **Step in** opens under one agent. It has the draft and the acts of that
  agent's conversation, so words begun in one place go on in the other. Only that
  agent gets them.
- **What holds it up** says why the task stands still, what it waits for and until
  when. What holds a part up is told on the line of that part, and what waits for
  the person stands where it can be answered. Neither is repeated.
- The parts are one tree. Arrow keys walk it. Parts that can start are started
  one by one or all together.
- The story of the task is [a conversation](105-desktop.md) with a heading for each
  day. Its menu can narrow that same story to exchanges with the person, who took the work or its results. One switch leaves only what was said.
- Above the box at the foot stands who gets the words at once. While an agent
  waits for an answer the box belongs to its question, and a button leads there.

The story is the page. Everything else above stands in one column beside it, in
the order it is told here, and the button in the page's head opens it. Where the
window is narrow the column covers the page.

## All the work

Home has one line for the team, the machine and the usage. The team's numbers
stand on its button. Opening it lists the team [by its members](106-members.md),
or everyone who is not finished yet under the task or conversation they work for,
with the same lines as on the task page.

The machine is read only while somebody looks at it. The window opens Home again
with `machine: true`, and the readings arrive as a row on the CHANGE stream. The
timer that asked every two seconds is gone, and with it the `load` press.

## Permission

An act shows its input as named values when it is one set of them. The exact text
stays in its record. A reason typed under a permission is sent with a refusal, by
Enter as well.

## Where it lives

| What | Where |
| --- | --- |
| Order of a team, its members, holds, reach, progress | `core/team.ts` |
| A task told as a conversation | `assistant/story.ts` |
| The column beside a task | `organisms/task-desk.tsx` |
| Stepping and settling by keyboard | `core/keys.ts` |
| Named values of an input | `core/input.ts` |
| Team, holds, stepping in, everyone | `organisms/team.tsx` |
| The tree of parts | `organisms/parts.tsx` |

The four words of a team (you, busy, held, finished) are read from the section
and the signal the host gave the row. The window does not work out a state again.

## Not done here

- A change reaches the agents that hold the task. The page says which ones before
  it is sent. Whether each has read it is told only by its count of waiting
  messages.
- The story shows the lines the page has. Earlier ones are loaded with the button
  above them, or by looking for a word in them.
- An agent's line links to its conversation. A view of the seat beside the task
  comes from its own change and can take that link's place.
