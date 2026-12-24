# 225. Saying a thing where it belongs

A person says something once and expects it to hold for as long as they meant it: for this answer, for the whole task, for
every later piece of work in the project, or for one role. This serves goals 1, 5 and 6 of [the purpose](../purpose.md). It adds
no store of its own. Everything here goes through the message, the change of a task and the lesson that Daoris already had
([61](61-learning.md), [97](97-context.md), [D46](../decisions/D46.md), [D47](../decisions/D47.md)).

## What happened

In a real window a person had a new project and wanted to tell it its background.

| What they met | What was behind it |
|---|---|
| The only way was *Add or correct something*, deep in the column at the right | The box, where they were typing, led nowhere else. In the column the form stood under the usage of the window, with its button below the fold |
| *Add* stayed grey until *Why* was filled in | The door for agents asks for a reason, and the person was held to it |
| They could not tell who would see it, or whether it counted now or later | The form named an audience and said nothing of the agent in front of them |

Reading the code beside the page showed more of the same kind.

- Under *This agent* the form said that the words stay in the conversation. Work puts what is said to a task's writer on the task,
  so its reader and the next writer have it too.
- Under *This project* it spoke of new assignments alone. A direct conversation is told with the person's next words.
- *This project* was also offered where there is none. There it means all work without a project.
- After it was saved from a task, the lesson lay in a closed fold.

## Four places for words

The plus menu of the box has them, in a conversation and on a task's page. What is typed goes along into the form and leaves the
box once it was added, so nothing is written twice. Cancelling the form leaves the box as it was.

| Place | Whom it reaches | From when |
|---|---|---|
| The box itself | The agent there. Said to a task's writer, also its reader and whoever takes the task up | Its next step |
| *Change the task* | Everyone on the task | Now |
| *Keep for later work* · *Project background* | All new work on the same ground, writers and readers | In a direct conversation from the next message. An agent on a task keeps what it began with |
| *Keep for later work* · *Role practice*, or a companion's own | That role there, or that companion anywhere. No reader | The same |

The form says both in two sentences, for the place the person stands in. On a task it names *Change the task* as the way to reach
those at work. The form is the first thing in the column. What was kept from this very work stands open below, to be
corrected or withdrawn.

**The ground** is the project and the repository together, as D46 has it. Where a project was chosen without a repository, the menu and
the form say that the work in its repositories is left out. With both, both are named.

**A correction or a withdrawal** says, before and after, who follows it and from when: this conversation, or on a task's page any direct
one that goes by it, with the person's next message. An agent already on a task keeps what it began with.

**Files** in the box go along with *Change the task* and with words for the agent, by the way the box itself sends them. The form shows
them and waits for one that is still being read. A lesson is words alone, so its form names the files that are not sent. Those stay in the
box, and so do files where the form was not begun from it.

## A reason

The person may give one and never has to. None is made up: the record holds an empty reason, the agent is given the words with
their source and no line for a reason, and the page shows none. An agent still has to give one, since its experience is weighed by
it ([D46](../decisions/D46.md)). Its door is as it was. [Work](../../src/Daoris.Work/Team.cs) holds only the person's own request to less.
A correction that changes nothing cannot be sent.

## One source each

- [`effectOf`](../../src/Daoris.Page/src/core/context.ts) says whom words reach and from when, `changedFrom` from when a change counts, and
  `filesOf` which files go. `destinations` lists where words can go. The menu, the column and the task's form ask them.
- Which places are offered is still Work's and the runtime's to say, through the acts of the task and the conversation. No role
  can do more or less than before.

## Not chosen

- **Have the box guess where words belong.** A wrong guess makes a passing remark a rule, or loses one.
- **A switch in the box for where all words go.** Left on, it would keep the next message too.
- **Fill in a reason such as "the person said so".** The author already says that.
- **Tell a task's writer of a new lesson at once.** D46 keeps an assignment as it was given.
- **A page of project knowledge.** It would be a second place for what each conversation and task already shows.

## Evidence

Seen to fail first: [BoardTests](../../tests/Daoris.Work.Tests/BoardTests.cs) for a reason left out by the person and by an agent, and
[context.test](../../src/Daoris.Page/src/core/context.test.ts) for the sentences in each place, in both languages, and for the words
taken along. [AlongTests](../../tests/Daoris.Host.Tests/AlongTests.cs) keeps a rule without a reason through the host and finds it with
the next message. In a headless browser the gallery's `context` state goes from the box to the saved words in five frames.

## In the Windows desktop

In the [empty-home run](224-handing-work-on-from-settings.md), each workspace's first chat kept a separate record through
the box as project background, without a reason. The coordinator's request contained no answers. Each editor session
started with just its own project's record and followed the role's instructions to return the facts with their source.
Changing the request to cover rain changed one result without changing either record. After a restart, correcting the
second project's background in Context replaced the earlier record. A new direct chat there received just the replacement
and gave its new number and both new locations.

## Limits

- Before a project has any conversation or task there is nowhere to keep its background: a lesson names the work it came from. The first
  message can say it, and the menu keeps it from there.
- A conversation in a folder that is no registered project counts as work without a project, and the form says so.
- Words left in the form of a conversation are not among the unsent ones named over the box.
