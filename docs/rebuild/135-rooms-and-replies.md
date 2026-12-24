# 135. Rooms in projects and replies to a conversation

Someone planning a weekend has two groups to ask. They should be able to ask from the assistant,
keep talking, and get a single answer there. The projects can each have a room called Planning.
This serves [goals 1, 2, 3 and 8](../purpose.md).

## Where the work goes

A project on the left can have named rooms. A room is the pair of workspace and name. A repository
with no named workspace uses its project name in the picker. Picking a room addresses ordinary work
there. Work that needs a checkout names a repository instead. The room has no repository requirement
and grants no shared writable folder. Each task uses its usual working folder.

Use the plus by a project to start there or name a room. A new name needs no registration. Work in
the room puts it on record. The first conversation can start outside any project. A part naming a room
then needs its destination workspace. Starting inside a room, leaving the place out keeps it there,
choosing just another room uses that workspace, and choosing a workspace alone goes to its top level.

Settings follow machine, workspace and room. The room and its grants live together under
`settings/rooms/<workspace>/`. An unqualified room file cannot supply either to two projects.
The task record and the results brought to a later writer likewise use both names. The agent can
look up earlier work through `record`. Existing role settings can address one room or give wider
reach. A person's choice of destination does not widen the agent's reach.

## Where the answer goes

[Asking](118-asking-a-colleague.md) is enough for a question. A helper works beside its caller.
An independent assignment uses [the existing split](63-across.md). Opening another top-level request
would lose the connection. Giving the conversation a synthetic parent task would turn casual messages
into requirements and the end of the conversation into a submission.

Instead, a part records its parent task or the conversation that sent it. An agent can call `split`
from that conversation. A person can press it on the session row, with the same children and material
selection. The agent learns of a person's assignment with the reply, without a turn just to announce it.
Further delegation uses the usual task tree. The origin in `answers` is a row id, including `session/…`.

Each result travels back through Work's recorded offer. If a turn is under way, the reply goes to the
next one. A stopped conversation can receive it after resuming. The result remains on the part even if
the conversation has ended. The transcript matches a return by its operation id to the result at the
time Work offered it, and so do [the list and the box](223-words-for-the-person.md). Agent instructions stay in
the agent's input. Replies do not count as questions from the person. No provider adapter owns this routing.

## Two runs

In separate, isolated desktop homes two projects each had a Planning room. Only room settings named
the meeting places and times. The assistant had neither a project nor a repository.

1. The agent sent both parts at once. The first reply reached the original conversation while the
   other part was still out. The console closed after the second reply arrived but before the summary.
   Reopening continued that conversation without another request.
2. In a fresh conversation the person sent both parts through the session press. The assistant received
   the assignments with their answers and produced the same two arrangements in that conversation.

Both used Claude Opus 5.6 at xhigh. The guide in each project returned Saturday 19:25 at one gate and
Sunday 06:40 at a different bridge, respectively. Host tests also used two different stand-ins. These runs
do not establish a live cross-provider handoff. No invitation was sent.
