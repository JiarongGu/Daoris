# 156. Whom a project usually works with

A person works with the same few companions at a project: one writes the notices, one checks the figures. They ought to be at
hand there, for the person and for whichever agent shares out the work, and what each of them finds out ought to come back under
their name. This serves goals 1, 2, 4 and 6 in [the purpose](../purpose.md) and goes on from [companions](151-companions.md) and
[several in one chat](152-several-in-one-chat.md).

## What was missing

| What there was | Why it was not enough |
|---|---|
| A role at a project | It says what the work is and what it may do, and not who does it |
| A companion | They were known to the person alone. Every list showed all of them alike, in the role each last had anywhere |
| Handing work to one of them | `split` and `open` took a companion's id, and nothing ever told an agent an id |
| `ask` | It reached a role or a session, and never someone by name |
| A part that came back | It named the role and the maker, and not whom it had been given to |

## What it is

A project's own settings can name its usual companions:

```json
{ "version": 1, "regulars": { "c-1": { "role": "writer", "for": "Writes the notices" }, "c-2": {}, "c-3": false } }
```

Each entry stands under a companion's id. `role` is what they usually work as there and `for` is what they are there for. Both
can be left out. A workspace's entries hold in its rooms and repositories too. A narrower file adds to them, says something
else of one or leaves one out with `false`. It belongs to a project, so the machine's own file, a grants file and a plugin
refuse it. A workspace is enough: no repository is needed.

**It is a suggestion.** Everyone else can still be named, asked and given work. It allows nothing:
[doors and delegates](39-configuration.md) decide what an agent may hand out and to which role, whoever is named.
An id whose companion was removed is passed over.

## Where each one finds them

| Who | Where | What they find |
|---|---|---|
| The person | [Whom a new conversation is with](159-who-to-talk-to.md), and *Who takes it up* in each part handed on | Those usual where the work goes come first, with what they do there. Choosing one at the start brings their usual role. In a part it does so unless the person chose a role |
| The person | The box of a chat | They come first among those who can be asked in, in their usual role |
| The person | *Usual companions* beside a conversation or a task | Each with a press that gives them a part and one that asks them into the chat. Their name leads to their latest conversation there |
| The person | Settings › Roles, at a workspace, room or repository | Choose, say what for, take out, bring back. Each press is saved at once |
| The person | [The companion's own card](166-where-a-companion-works.md) in Settings › Companions | Every place they are usual at, with the same presses, and a new one |
| An agent that can hand out work | Its instructions, when it starts | Who is usual there and wherever else its parts can go, with id, role and purpose |
| Any agent | `status {"colleagues": true}`, at any time | Those usual there, then the others the person has named, each with [where else they work and as what](170-who-works-where.md) |

A change reaches an agent already at work. Its instructions stay as they were, because they are what it started with, and the
lookup answers from the settings in force. The host hands every session the present list whenever settings are read again, the
way it does with delegates.

An unsent opening follows the same settings. Choosing people before their project or room gives them the same roles as choosing
the place first. Editing those duties in Settings updates the draft too. A role the person explicitly picks in the opening stays
with that companion in the draft, even when the order changes. Only the resulting roles go to the host.

## Handing out and coming back

- **A part or a task.** `split` and `open` take `companion` as before. An id nobody has is refused at once, with who there is,
  and nothing is handed out. The part's result says whom it was given to.
- **A question.** `ask` takes `companion` beside `role`. It starts a conversation with that one, in that role and with what they
  learned, and does not go to whoever else has the role. The answer returns [as any answer does](118-asking-a-colleague.md). It names the
  session to [ask them more](168-asking-on.md). Naming the companion again starts another conversation, which knows nothing of the first.
- **A word in the chat.** Only the person asks someone into it.

## What was not chosen

- **A list that shuts others out.** The person would have to keep it complete, and an agent would be stopped for asking the
  right one.
- **Permissions or a maker for each entry.** Both belong to the role.
- **Choosing for the agent.** It reads what each is there for and decides. Nothing ranks them.
- **Learning who is usual from past work.** The person says it, and can see and change where it is said.

## What it does not do yet

- A role with no delegates is not told of anyone when it starts. It can look them up, and `ask` or `split` still follow its
  doors.
- An entry for a companion who was removed stays in the file until it is taken out.

## Where it is held

[Companion](../../src/Daoris.Configuration/Companion.cs) reads the entries and makes the lists,
[WorkService](../../src/Daoris.Work.Service/WorkService.cs) answers the lookup and refuses an unknown id, and
[Question](../../src/Daoris.Runtime/Question.cs) asks someone in particular. The page has
[whom to offer first](../../src/Daoris.Page/src/core/regulars.ts), [the group beside the work](../../src/Daoris.Page/src/organisms/regulars.tsx)
and [the settings](../../src/Daoris.Page/src/organisms/setting/regulars.tsx).

[The host test](../../tests/Daoris.Host.Tests/RegularsTests.cs) chooses them through Settings, changes them while a conversation
goes on, and follows a part and a question to two of them and back. Its agents are scripted: it proves what each was given, not
whom a model would choose. [The page tests](../../src/Daoris.Page/regulars.test.ts) hold the order and roles offered, giving a
part and the settings.
