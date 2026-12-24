# 151. Someone in particular

A person works with an assistant for months and comes to know it. It listens first, it once forgot a correction and has read the end
of every issue first since. Then the work moves: another role, another project, another model. This serves goals 4, 5, 6 and 9
in [the purpose](../purpose.md) and goes on from [roles](39-configuration.md) and [learning](61-learning.md).

## What was missing

A personality could only be written into a role's instructions, and what an agent learned for itself could only be kept as
[the practice of a role at a place](61-learning.md#one-operation-for-three-audiences). A host run with test drivers showed what follows:

| After three months | The habit is there |
|---|---|
| The same one, the same role and project | yes |
| The same one, the same role in another project | no |
| The same one, another role in the same project | no |
| Someone else in the first role and project | yes, as if it were theirs |

So two things were tied together. The post kept what belonged to the one who had held it, and the one who had held it lost it.

## A role and a companion

A **role** says what the work is, which maker does it and what it may do. A **companion** says who does it. The person names
companions in *Settings › Companions*, by a name and a few words on what they are like. They are kept in the person's own file:

```json
"companions": { "3f9c21ab": { "name": "Wren", "instructions": "Listens first and answers in a few plain words." } }
```

The key is the identity. The page makes it, everything on record names it and no renaming changes it. The name is for people and
for the companion. [A picture](162-a-face-for-a-companion.md) can stand beside them, for the person alone, and so can [the conversation they were kept from](167-taking-somebody-along.md). Only the machine's file takes `companions`, since they are the person's and no project's.

Under the box where new work begins, *Companion* stands beside the place. It goes with the team as with one agent, and with any role.
Nothing is shown there until someone has been named, and *Nobody in particular* works as before.

## What goes where

| | The project | The role there | The companion |
|---|---|---|---|
| Rules, facts and conventions | stays | | |
| What the post has learned to watch for | | stays, whoever holds it | |
| Who they are, and their own ways of working | | | goes along |
| Permissions, maker, model, account | as before | as before | never |

- **Who they are** follows what the role is told, in the instructions [pinned at the first start](41-runtime.md). The text says that
  the role and the project decide where they differ, and that being someone permits nothing. A renamed or edited companion is
  met that way in new work. An open conversation keeps what it was started with, also after they were removed.
- **What they learn for themselves** is a lesson with the audience `companion`. It is given to them wherever they work next. It is
  replaced and withdrawn like any lesson, from wherever they are, and not by anyone else. In an open conversation a change
  arrives [with the person's next words](61-learning.md#a-conversation-without-a-task). It can name
  [what was said that it came from](153-what-changed-their-mind.md), and no other agent finds it in the record.
- **Permissions** are read from the role and the place alone. The host test compares the rules of a session with a companion
  and one without. They are the same set.

Tasks and conversations keep the companion id. A later writer of the same task keeps that id until
[the task is given to somebody else](226-taking-up-unfinished-work.md), as does a conversation
[opened from another](92-branches.md). A helper shares its parent's instructions as before. An independent reader,
a colleague answering a question and a retrospective do not inherit the writer's personal lessons.

The person or an agent can name a companion by id when opening work or handing on a part. On the page the same picker
appears beside each destination. An agent uses `companion` on `open` or on a child in `split`. A part without an id goes
to the role alone. The ordinary rules for choosing a destination still apply. Two named colleagues in the same role can
each give their opinion on the same question. Repeating it to the same one is still a duplicate.

If the settings no longer name a companion, the opening box disables Send. A start that names a missing companion
says so in the conversation. Nobody takes their place silently.

## What was not chosen

- **A role for each one.** The duty, the permissions and the project's experience would be copied with every personality.
- **The name as the key.** Two can share a name, and one can be renamed.
- **A memory of their own.** Lessons already have a source, a reason, corrections and a replay. A second store would need them again.
- **Everything they ever learned.** A project's rules would follow them into another project. The `learn` tool asks for a way of working,
  without this project's facts. Whether an agent keeps to that is its judgement, and the person can read and withdraw each one.

## Where it is

[Companion](../../src/Daoris.Configuration/Companion.cs) holds who they are and joins it to a role's instructions.
[Guidance](../../src/Packages/Daoris.Runtime.Facts/Guidance.cs) selects by the id. [Learning](../../src/Daoris.Work.Service/Learning.cs) decides who may
change what. The page has [the choice](../../src/Daoris.Page/src/molecules/directory.tsx) and
[the settings](../../src/Daoris.Page/src/organisms/companions.tsx).
[The host test](../../tests/Daoris.Host.Tests/CompanionTests.cs) follows one through a restart, three months, another role, project
and maker, someone else in the first post, a new name and a correction.

[A project can name whom it usually works with](156-usual-companions.md), and [several can talk with the person in one chat](152-several-in-one-chat.md).
