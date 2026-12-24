# 157. Reading a companion's history in another service

A companion can find a change of mind by words other than the ones it uses today. A reader
can find the earlier version that still applied before a writer's work. The same question
comes up in the desktop, at the next start and in an extension that indexes the conversation.

[Guidance](../../src/Packages/Daoris.Runtime.Facts/Guidance.cs) now travels with the session facts.
Work writes [the lesson](153-what-changed-their-mind.md). The window previously selected a scope
and grouped its revisions again. A subscriber had to decode the event and index the lesson by
number a third time. They now share the record reader. The host keeps its choice of reader,
its permissions and the decision to share a piece of work.

## A separate consumer

A service can use the [extension contracts](100-plugin-services.md) and
`Daoris.Runtime.Facts` without loading the session runner. Follow `RuntimeProtocol.Requested`
and `RuntimeProtocol.Learned` from the start. Use a new history for each record opening.
The requesting session's subject gives the session number. The requested fact supplies the
companion's stable id. A role may serve different companions, even in a single conversation.

```csharp
var history = new Guidance();
// For each learned fact, in order
var lesson = history.Fold(message);
var exact = history.Find(lesson.Id);
var later = history.EndOf(lesson);
var versions = history.HistoryAt(workspace, repository, role, companion);
var current = history.At(workspace, repository, role, companion);
```

A topic index keeps the lesson id with its hit. Look up the exact record to show
`Cited().AsInstruction()` with its original attribution. For a change of mind, index the new
version and connect it to the old one. On withdrawal, retire the hit. A quotation is attached
to its speaker and occurrence. The same words from someone else remain a different source.
Use the existing `record` tool with the lesson number for the surrounding lines.

## Verification

[The history test](../../tests/Daoris.Runtime.Tests/LessonHistoryTests.cs) covers two audiences,
changes, a withdrawal and an independent reader. In a separate host trial a scripted companion
called `learn` with two quotations. An installed service used an in-memory graph rebuilt from
the record and replied through a role's `recall` door. Asking by a colleague's words in a new
role outside the project found the revised lesson. The colleague's own search came back empty.
A second trial reopened the record and withdrew the lesson. The next search returned no hit.

The extension owns topic retrieval. The protocol and kernel take no dependency on an index,
a model, a network connection or a second durable database.
