# 170. Who works where

A lead in one project needs somebody in another. The person gave Fern that project this morning, long after the lead began. The lead ought to find
them, see what they do there and hand them the part, without the person saying any of it again. This serves goals 1, 2, 4, 6 and 8 in
[the purpose](../purpose.md) and goes on from [usual companions](156-usual-companions.md) and [where a companion works](166-where-a-companion-works.md).

## What was missing

| What there was | Why it was not enough |
|---|---|
| `status {"colleagues": true}` | It told who was usual at the asker's own place. Everybody else came with a line on their habits, and nothing said they had another project |
| The list a role starts with | It did name people elsewhere, as things stood then. The lookup it pointed to for later could not say the same |
| The same person at several places | The starting list gave their name, id and habits again for each place, and read the settings again for each |
| Somebody taken out of one room | They were left out there without a word, so a different duty and no duty looked alike |
| A role that may hand work to a whole workspace | Its parts can go to every room there, and it was not told who is usual in those rooms |

## What it is

One roster, put together from the `regulars` each project's settings hold. Each person stands in it once, with what they do here and a line for every
other place that says something of its own:

```text
Usually here:
- Wren, companion c-1, usually lead: Listens first.
  - in room beds of garden, usually editor: Names the beds
- Fern, companion c-2, usually editor: Keeps the plant list
  - not in room beds of garden
  - in repository site of web, usually editor
  - in lake, usually editor: Meets visitors

Others the person has named:
- Moss, companion c-3: Counts twice.

What these roles do there:
- editor in repository site of web: Knows the site.

Contacts for your role: editor in any project. To choose somebody in particular, give their id as companion beside the role.
```

- **A workspace holds in its rooms and repositories.** They get a line only where they say something else, or leave the person out.
- **What somebody does at a place** is what the person wrote there. Where they wrote only a role, the role's description at that place says it, once for
  everybody who has it.
- **Contacts** come from the same targets a refused `split` names. A contact is not a grant to act.

| When | What an agent is told |
|---|---|
| It starts with contacts | The roster for those places. Somebody taken out of the only place named is not offered there |
| It asks, at any time | The whole roster and the contacts its role names, from the settings in force |

A change in the settings reaches a conversation under way as [it did before](156-usual-companions.md#where-each-one-finds-them): the host hands every session
the present list, and the next lookup answers from it. The text a role started with stays, and says where to look.

It ranks nobody and permits nothing. Whoever is usual here comes first, and the others stand in the order of the settings.

## What was not chosen

- **A second list for other projects.** It could disagree with the first. The start and the lookup differ only in how much of the one list they show.
- **Showing only the places the role can hand work to when it asks.** Knowing that somebody is in another project helps also where the answer is to ask them here.
- **A message to every agent at each change.** Most have no use for it, and it would put a turn into their work.
- **Working out for each person whether a part may go to them.** `split` decides that. A second judgement could say yes where it says no.

## What it does not do yet

- It tells what somebody is there for, and not which task they have in hand now. The person sees that on [the companion's card](166-where-a-companion-works.md).
- `ask` brings somebody in where the asker works, or at the one other workspace the role names. It does not send the question to their own project.
- A role can see colleagues without naming any delegates. An answer and a part of the work are separate actions.
- A repository that has settings and is not registered is told like any other. A part for it is refused.
- Every open conversation carries the roster, and it is written to each of them again when the settings change.

The list a session carries has a new shape, and no older one is read.

## Advice and work

An exhibition coordinator can ask the gallery about a room while keeping the whole job. The old role card suggested enabling
`split`, and the opening instructions offered to create projects even when the agent had only `ask`. The role card now shows
both actions with their effective permission, including approval or absence. The opening describes each available action and
mentions project creation only with `split`. The team view and settings use the same label for the destination, including
a room. No change to how a tool is granted or judged, and no second copy of the permissions on a contact.

## Where it is held

[Companion](../../src/Daoris.Configuration/Companion.cs) puts the roster together and words it, [Profile](../../src/Daoris.Configuration/Profile.cs) reads it once for
the start and the lookup, and [WorkService](../../src/Daoris.Work.Service/WorkService.cs) answers from what the asker's session carries.

[The roster test](../../tests/Daoris.Configuration.Tests/RosterTests.cs) has somebody at four places who gets a project later, asks from the workspace and from
one of its rooms, and narrows what the role may hand on. [The host test](../../tests/Daoris.Host.Tests/RegularsTests.cs) gives somebody another
project through Settings while a conversation goes on, and its agent finds them there. Its agents are scripted.
