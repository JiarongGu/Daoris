# 103 · Files that go with the work

Someone asks for a notice from a price list in Excel, a signed letter in PDF and a photo of the shop front. The writer has to
open those three files, and so does whoever checks the notice. A week later the price list changes. The next writer, the
colleague who looks up one row and the reader then need the new list, each in a folder of its own and maybe on another
system. This note says how a file gets there. It goes on from [the tide table](66-materials.md), where a request could carry
text only, and from [the files handed back](101-results-kept.md).

## One name for a file

[`KeptFile`](../../src/Daoris.Runtime.Protocol/KeptFile.cs) is the one type for a file that travels, whoever gave it:

| Field | Holds |
|---|---|
| `Name` | The giver's own name for it. For a file from an agent, its place in that agent's folder |
| `Path` | Where Daoris keeps it, from Daoris's home |
| `Bytes` | Its size |
| `Type` | The kind of picture, told by its first bytes. Nothing for any other file |
| `Shown` | The smaller copy a model looks at, where the picture is too large or of a kind not every provider takes |
| `Reading` | An optional text file for the agent, with its own path alongside the original document |

- A file someone gives is kept at `attachments/<content>/<name>`. The same content under the same name is kept once.
- A file an agent gives is kept at `results/<session>/<request>/<name>`, which is where a hand-back goes too.

The bytes are never changed or converted. The record holds these fields and no full path, so it stays true when the home
moves or an agent runs on another system. A character that some system does not allow in a file name is replaced in `Path`
only. `Name` stays as given.

## Where an agent finds it

Every agent finds a file at `.daoris/<Path>` in its own folder. That place follows from the record alone. Work can write it into a
brief before anyone knows who will read it, and it is right for the writer, a colleague, the reader and the next writer alike.

[Runtime](../../src/Daoris.Runtime/Placing.cs) puts the files there through Hal before it gives a turn or a message to the
driver. It takes every file the conversation was ever given, once each time the session is started. So a session that is
started again, or goes on with another provider, has all of them. A copy that differs from the original is replaced.

The folder is named the way [Daoris's own system names it](102-execution.md#names-of-folders), and Hal does the writing. An agent in WSL
reads the same relative path in the same folder. Only the full path of a picture for a driver is translated, by `RunMachine`.

- `.daoris/.gitignore` holds `*`, so version control takes none of it up. [Copies](49-layer-5.md#copies) treats `.daoris` as
  files that can be made again, so it never holds back a checkout.
- A file that cannot be put there does not stop the turn. The agent reads which one and why.
- When an agent gets [only the beginning](175-files-already-read.md) of a past reading or call, a plain window with
  [read_source](177-going-back-to-the-original.md) can open the record directly. Other readers with file access
  get the whole text in their folder, under `.daoris/originals` or at the kept result's path.
- Pictures also go to the model itself, up to 5 MiB each and 20 MiB in one message. Past that they are in the folder
  like any other file.

## Through the work

A request's file is a `Material`, as before. It holds either the words of a text or the file. A file under a name the
task already has becomes its next version. The rest stay.

| Who | Gets |
|---|---|
| The first writer, and every later one | The current version of each file, the files of the draft it goes on from, and the files its colleagues gave back |
| The writer at work when a new version comes | The new version, with the words of the change |
| A part | The files its lead named, in their current version |
| Whoever is asked something | [The files named with the question](180-files-between-colleagues.md), each in the version named |
| The lead | The files a part handed back, with its answer |
| The reader | The current version of each file and the files of the result it checks |

The words and the files come from one list ([`Grounds`](../../src/Packages/Daoris.Work.Facts/Grounds.cs)), so nobody is told of a file it does
not get. They travel side by side: the `files` attribute of `session.start@1` and `session.say@1` holds the list. No
step looks for a file in the prose.

A file given in a conversation that works on a task becomes a version of that task's file, exactly as one given with a change.

**An agent hands files on by name.** `open`, `split` and `redirect` take a material by its name alone. The name can be:

1. a file of the agent's own task,
2. a file that came back to it with an answer,
3. any other its conversation was given, in the latest version or as `plan.docx, version 1`,
4. a path in its folder. `./plan.docx` always means the one in the folder.

For the last, Work asks Runtime to keep the file first (`session.keep@1`), under the same checks as a hand-back. Whoever gets it
reads it as it was at that moment. If it cannot be kept, nothing is opened and the agent reads why.

## On the page

A person picks, drops or pastes any file, in a new request, a conversation or a change to a task. A message that still waits
keeps its files when its words are changed, and brings them back to the editor when it is taken back.

- Plain text goes as its words while all texts of the message come to no more than 64 KiB. Texts picked together that do not fit go as files, all of
  them. Recognised document formats travel as files even when small.
- A second file of one name in a message gets [a name of its own](182-many-files-at-once.md#names).
- Everything else is sent to the host in parts of 3 MiB and kept before the message is sent. The draft then holds only its
  name and place, so it survives a restart whatever its size.
- A part that arrives twice is taken once. If Daoris was closed in the middle, the page asks for that file again.

The task and the conversation list each file with its versions. It opens on [the desk](90-results-desk.md) from where Daoris keeps it,
even when the folder it was used in is gone, and it saves byte for byte. **Add to message** on the desk hands on the file
itself. The original is accompanied by [extracted text](142-independent-consumers.md) when the reader finds words.

## What this does not do

- For encrypted, damaged or image-only files an agent may still need a program to read the original.
- Only files travel. A folder can be handed back, where it stands for all it holds. It cannot be given as a material.
- A file is held in memory while it is sent, kept or put in a folder. That is fine for documents and not meant for video.
- Nothing removes kept files yet. They go with the home.
- In a folder a person opened a conversation on, `.daoris` stays after the conversation ends. It can be deleted. The next start
  puts back what it needs.
- A very long name can fail on a system with a shorter limit. The agent is then told, as above.

## Why this way

Orca at `3e8ba6e3bf3` also sends a pasted or picked file in chunks to a store beside the chat
(`src/main/ipc/agent-attachments/agent-session-attachment-upload.ts`), into the environment the chat runs in, and gives the
agent the stored path. We took the parts. The path did not fit, since here one file is read by several agents in turn, and the next one can be in
another folder or on another system.

Rejected:

- **A full path in the brief.** It is true for one reader on one system.
- **Asking for each file through a tool.** Every provider's agent can open a file in its folder. Not every one takes a
  binary result.
- **Links in place of copies.** An agent that saves over a link changes the original.

## Checks

| Test | Shows |
|---|---|
| [`PlacingTests`](../../tests/Daoris.Runtime.Tests/PlacingTests.cs) | The bytes in the folder, a changed copy put right after a restart, a missing file told, pictures in their smaller copy |
| [`HandedFileTests`](../../tests/Daoris.Work.Tests/HandedFileTests.cs) | Writer, part, lead, reader and next writer each get the version in effect, and a file from an agent's folder |
| [`MaterialTests`](../../tests/Daoris.Host.Tests/MaterialTests.cs) | A workbook from the page to a writer and a reader of two providers, then its new version |
| [`InspectionTests`](../../tests/Daoris.Views.Tests/InspectionTests.cs) | A given file opens from where it is kept, and nothing else of the home does |
| [`materials.test.ts`](../../src/Daoris.Page/src/core/materials.test.ts), [`drafts.test.ts`](../../src/Daoris.Page/src/core/drafts.test.ts) | What goes as words and what as a file, the parts, hundreds of files, a file taken away while it is sent, a draft after a restart |

They use stand-ins for the providers. An agent that opens a real workbook with its own tools, on Windows and in WSL, still
has to be tried.
