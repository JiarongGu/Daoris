# 101 · A result outlasts its room

Work without a repository ends in something a person keeps: a notice, a workbook, a set of pictures. Its writer works in a
room of its own, and the room is cleared when the work ends. This note says what stays, who reads it next and how the
person settles which version it is. It adds to [plain work](49-layer-5.md#plain-work) and has no store of its own.

| Step | What stays |
|---|---|
| Handed back | The text on the record, and the files the agent named |
| Being read | The same version, given whole to the reader |
| Sent on, by a reader, a change or a lost writer | The version nobody approved, with its findings, in the next writer's start |
| Taken by the person, or passed | That version, given to everyone who works on the task later |

## Files

`hand_back` takes `files` beside `result`: paths in the session's folder, where a folder stands for all it holds. The agent
chooses. Nothing it did not name is kept, so working files go with the room.

Runtime copies them through Hal to `results/<session>/<request>/<name>` under Daoris's home before it answers, beside the
large act results it already keeps there. The room can go as soon as the session has closed, so a later copy would race it.
A file that is missing, reached through a link or outside the folder refuses the hand-back with the reason, while the agent
is still there to put it right. Copying does not hold up other sessions. A request taken up again after
a restart writes the same place.

Every driver uses the same door to propose an act. Its file locations travel separately from the result text, so
a list in the prose can never select files. The request carries the names in its `files` attribute. A custom `description` of
the door still applies. The kept list is on `act.ended@1`, `session.closed@1` and Work's draft. Each agent that is given the
result finds every file [in its own folder](103-materials.md#where-an-agent-finds-it): the reader, the next writer, and the lead a part
answers. They are told to copy a file elsewhere before changing it.

The task lists the files of its newest version. They open and save on [the desk](90-results-desk.md) through the same read
as any other file. Files of an earlier version stay on disk and are named in the history, but the window does not open them.

## The draft in hand

A new start used to drop a draft unless a reader had passed it or its role could revise by itself. The next writer then had
the findings without the text they were about. The draft now stays until another is handed back. The writer's start says
which case it is: findings to use, nobody has approved it yet, or it was written before the latest change. A
replacement after a failed or lost writer gets the same draft again. The next reader still sees neither the draft nor
the findings.

While the next writer works, the task still shows the last version, approved or not, and says
[why it is not the one to go by](222-current-result.md). `status` leaves `draft` empty until a new one is handed back, so
an agent reading it does not take the old text for the new result.

## Taking a version

`act.accept@1` is the person's. The window offers it as "Use this version" on plain work that is not a part, whenever a
version exists and no writer is on it. It can be waiting for the person, being read, waiting for parts, or stopped. After a
change that was stopped, it can be a version that had already passed.

It is a note on the task with the action `accept`, like a pause or a change, so the history and the story show who
took it and when. The version is marked `accepted` and the outcome is `accepted`, never `done`: what the reader found stays
as it was found. A reading under way ends and its verdict no longer counts. Parts still out are stopped, since nothing is
left to use them. The room goes back as after a pass. A later change goes on from the accepted version.

## Limits

- A change to a project's repository is settled by its checks and landing. It has no `accept`.
- Stopping a writer before it hands back still clears its room. Nothing was named, so nothing is kept.
- Kept files go with the home. Nothing removes them earlier.
- [Materials](103-materials.md) can include original documents. The receiving agent needs a tool that reads their format.
