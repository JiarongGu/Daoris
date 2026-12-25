# 180. Files that go to a colleague and come back

A person drops a floor plan, a price table and a list of three hundred names into a conversation. Another project's companion has to
check the table against the list, look at the second version when it comes, and send back a corrected one. This serves goals 1, 4, 5, 8, 10
and 11 in [the purpose](../purpose.md). It goes on from [materials](103-materials.md), [asking a colleague](118-asking-a-colleague.md) and
[asking the same one more](168-asking-on.md).

## What was missing

| What there was | Why it was not enough |
|---|---|
| `ask` | It carried words alone. An agent copied a file into its question, or named a path the other might not have |
| A colleague's folder, which is the asker's | Files were there, but nobody said which of several versions was meant |
| Someone already on duty elsewhere | They got no file at all, and `hand_back` ended their own conversation |
| `hand_back` with files | What a colleague or a helper gave back was kept, and the asker was never told where |
| [What the next writer and the reader are told](121-sources-in-a-handover.md) | The answer, without which version it was about and without the files in it |

Handing a part to another project with `split` already carried files both ways. So did a new version with `redirect`. That is unchanged.

## How an agent asks

`ask` takes one more argument, `materials`:

```json
{ "role": "guest", "companion": "c-2", "text": "What differs between the two? Does the list fit?",
  "materials": ["rooms.xlsx, version 1", "rooms.xlsx", "names.csv"] }
```

| Name | Which file |
|---|---|
| `rooms.xlsx` | The latest version this conversation was given |
| `rooms.xlsx, version 1` | That very one, however long ago it came |
| `.daoris/attachments/…/rooms.xlsx` | The one at that place, as the words told it |
| `./out/draft.md` | A file in the agent's own folder, copied as it is now |

A name the conversation does not know is looked for in the folder too. A file can have come from the person, with a brief or with somebody's answer.
Asking on works the same way, with `session` in place of `role`.

The call answers with what went and whose it is:
`Question 57 registered with rooms.xlsx, version 1, from person; rooms.xlsx, version 2, from person; names.csv, version 1, from person.`

## What the one asked gets

```text
What differs between the two? Does the list fit?

[Material rooms.xlsx, version 1, from person]
Open the file at .daoris/attachments/…/rooms.xlsx
[End of material rooms.xlsx]
```

Each file is in their own folder before they read this, with the bytes that were named. It is the same for a colleague brought in for the question,
one [asked on](168-asking-on.md) and someone at work in another project with a folder of their own. Neither side needs to know where the
other's folder is.

- **A text goes as a file.** The person's list may stand in the asker's conversation word for word. The one asked opens it instead. In the test two
  workbooks and a list of 25,893 characters come to 612 characters, the question included.
- **Versions stay apart.** Whoever is asked on hears of the next version as the next number. Where the asker's number already stands for something else
  with the one asked, the file gets the next free one there, and the call's answer has [both numbers](205-between-conversations.md). What still waits
  there counts too.
- **After a restart** the files are put back where the words name them, and the first question's are still there beside the new ones.

## What comes back

The one asked calls `hand_back` with a short `result` and the `files`, or just answers in words. The asker reads the answer and, under it,
`[file checked.csv] .daoris/results/…/checked.csv`. The file is in its folder. It can open it, hand it on by name with `split`, `open` or `redirect`,
or name it in the next question. Files a helper gives back arrive the same way.

`hand_back` ends whoever owes a result: a colleague, a helper, a task's writer. Someone on duty has a conversation of their own. While they answer
a question there, `hand_back` gives that answer with its files, and the conversation goes on. What they say afterwards in that turn is not the answer.

The [next writer and the reader](121-sources-in-a-handover.md) see beside each question which versions went with it, and beside each answer the files
that came back. They have all of those files in their folder.

## When it is not possible

Nobody is asked, and the agent reads why at once:

| | |
|---|---|
| There is no such file | Which name, and the last twenty files the conversation was given, with their versions |
| It is a folder | Name each file in it |
| It is reached through a link or lies outside the folder | Copy the file into the folder first |
| The one meant cannot be asked | As before, and no file is copied |

Permissions are those of `ask`. Whoever may ask a role may give it files, and nothing is copied that the agent did not name.

## How it works

[NamedFile](../../src/Packages/Daoris.Runtime.Context/NamedFile.cs) is the one way a file is written into words and found there again. Work used
it for briefs, and it moved down so that Runtime can write the same. [Handing](../../src/Daoris.Runtime/Handing.cs) reads from the record what a
session was given and in which order, so a name holds after the window was shortened. Files keep the form they had: a
[kept file](103-materials.md) with its bytes under Daoris's home, placed in a folder by the runtime.

What went with a question is on the record. For a colleague it is the start's own `files`. For someone on duty it is in `with` on
`act.outcome@1`, and the message to them carries `files` like any other. The answer carries `files` back.

`session.keep@1` finds names the same way. `split`, `open` and `redirect` can so hand on anything a conversation was given.

The record has new fields and nothing reads the old shape of a question with files. Use a fresh home.

## What was not chosen

- **A tool to fetch a colleague's file.** It would need both folders open and both sides to know the paths.
- **A shared folder for a group.** Someone would have to say who may write to it and which copy counts.
- **Sending every file along by itself.** The one asked would read what the question is not about, and the asker could not say which version it means.
- **Asking the agent for a version number each time.** The latest is nearly always meant.

## What it does not do yet

- A file from the agent's folder counts as a new version each time it goes along, also where it did not change.
- A question to a role that somebody on duty takes keeps the asker's numbers, since nobody knows beforehand who that will be. They can have a file of
  their own under the same name and number. Its place tells the two apart.
- `helper.start` takes no `materials`. A helper works in the same folder and is given places in its brief.
- A task's writer or a colleague that answers somebody else's question gives files only by ending with them. In words it can answer as before.

## Following a question

[The card](../../src/Daoris.Views/Exchanges.cs) lists each enclosure with its direction and, for the materials sent,
the version the recipient was told. Two replies with an identically named file open different originals. A batch uses
[the same list](178-batches-of-files.md) as any other message. The copy a driver sees may be shorter than the record.
[Outputs](../../src/Daoris.Page/src/assistant/works.ts) lists the files under the reply that brought them.
The handoff opens the same original by its address. Its name is only for display.

[Handing](../../src/Daoris.Runtime/Handing.cs) indexes names, places and contents while reading what the session
received. Asking about version 2 and then about version 1 leaves both numbers intact. Only different contents
competing for the same number need a new one. The last one given can still be named without its number.

A reply to a question taken by someone on duty carries the answering session in `answeredBy` beside the files.
An attempt's consumer can be gone or have changed when a reply is collected after a restart. Looking that consumer
up in the current table could lose the address for the next question.

## Where it is held

- [The host test](../../tests/Daoris.Host.Tests/CourierTests.cs) has a conversation without any repository ask another project's companion about two versions
  and a list, gets a file back, restarts and asks on with a third version.
- [The runtime tests](../../tests/Daoris.Runtime.Tests/HandingTests.cs) have someone on duty in another folder get a file that changes right after,
  give one back and go on, also when the program is lost in between. They hold the names and the refusals.
- [The work tests](../../tests/Daoris.Work.Tests/ActsTests.cs) hold what the next writer and the reader get.

The agents in these tests are scripted. A separate run used the Claude driver with Opus 5.6 at xhigh in two projects.
Of eight attachments the first agent sent only 2 and 6. After a restart it sent only the replacement for 6.
The recipient read the earlier 2 and the new 6 and sent a second receipt with the same name. Opening each receipt
from its card in the desktop showed the same mark for 2 and the corresponding mark for 6.
