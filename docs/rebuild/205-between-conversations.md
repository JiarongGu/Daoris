# 205. One piece of work between two conversations

A person has two conversations open in two projects. One needs the other to look at a table, send a corrected list back
and look again after a change. Both have work of their own. This is one use of [goals 1, 4, 5 and 6](../purpose.md).
`ask`, `materials` and `hand_back` ([note 180](180-files-between-colleagues.md)) already carry such an exchange. This note
says what went wrong when it was walked from end to end, and what holds now. It adds no door and no step for the person.

## What was wrong

| Walked | What happened | Now |
|---|---|---|
| The other conversation is busy, and Daoris closes before it reads the question | The question was gone. The asker heard "The one asked stopped before answering" although nobody had stopped | It is asked again when Daoris is back |
| Two versions of a draft are sent while the other is busy | Both arrived as version 1 | Each has a number of its own there |
| The person sends the other conversation a file of the same name meanwhile | The number told with the question led to the person's file | The number belongs to the file it was told with |
| The other conversation reads the question | It stood there like the person's own words, so the agent could not know that another agent waits, nor use what `hand_back` says about that case | It says which session asks and where the answer goes |
| A bare file name is sent twice, once meaning the asker's own file and once the one that came back | The receipt read the same | The receipt says whose file went |
| A second question to a colleague fails to start | The colleague who had answered could not be asked again | The next question goes on from the one who answered |
| The one asked is stopped | "has ended and can answer nothing more" | It says that the person can go on with it |

## What each side reads

The one asked:

```text
[from session:114, which gets the last words of this turn as your answer]
Is this version right?

[Material rooms.xlsx, version 3, from person]
Open the file at .daoris/attachments/…/rooms.xlsx
[End of material rooms.xlsx]
```

The one who asked:

```text
Question 186 registered with rooms.xlsx, version 2 (version 3 to the one asked), from person.
```

- **Each side keeps its own numbers.** The other conversation has a `rooms.xlsx` of its own, so the asker's second version
  is its third. The receipt has both numbers only where they differ. An answer that speaks of version 3 can be followed.
- **`from your folder`** stands for a copy of the asker's own file as it was at that moment.
- The next writer and the reader of a task see the same two numbers beside the question.
- The line about who asks is added for the agent. The record and the page keep the words and name the asker beside them.

## How it works

**A question that nobody read.** A request goes to one attempt of a session. Every attempt ends when Daoris closes. The
kernel keeps what an attempt had taken and closes what it had not, and it says which of the two it was: `kernel.interrupted`
or `kernel.ended`. The runtime used to treat both as an agent that stopped. Now only the first is told to the asker. After
the second, [Question](../../src/Daoris.Runtime/Question.cs) sends the same words and files to the attempt that follows, under
a new key since a key is good for one request. If the session is stopped or over by then, the asker hears that. A question
the asker took back by stopping is not sent again.

Several questions to one session leave in the order they were asked. Each waits for the one before it to be on its way, and
a question to somebody else does not wait. Daoris can also close before the last of them has left. When it is back, that
one goes after those that have to be sent again.

**Numbers.** [Handing](../../src/Daoris.Runtime/Handing.cs) used to count the files a session had read. It now also counts those
in messages waiting there and those in questions on their way to it. Two calls in one breath are numbered one after the other.
A number that words tell is bound to that file first. A file the person sends has no number in the words and takes the next
free one.

**Who asks.** The kernel knows the sender of every request. The runtime writes it on the question's entry, as it does for a
message. A question from the person's window or a service stays as it was.

## What was not chosen

- **Leaving the wait to the asker.** It heard at the restart that no answer comes. Asking again costs a turn and sends the
  files a second time, and the agent may as well give up.
- **Having the kernel move the request to the next attempt.** It would need to know which consumer follows which. The runtime
  knows that, and it already asks for the session's attempt when it sends.
- **One numbering for everybody.** The person's own files would change their numbers as soon as somebody else sends one.

## Choosing who to ask

Type `@` in a conversation or choose *Ask another conversation* under the plus button.
The [composer](../../src/Daoris.Page/src/assistant/box.tsx) uses the existing suggestions and
[the same search fields as the session list](../../src/Daoris.Page/src/core/exchange.ts).
It shows the conversation title and who is there. Busy conversations can receive questions too.
Selecting a result puts the request and the other conversation's number in the draft. The person
can change or remove it. On Send the agent reads it as an ordinary request and can use `ask`.
The suggestion itself neither calls a tool nor copies the other conversation's text.

## Limits

- The person names the other conversation. Its number is under its details. No agent looks through the person's conversations
  to find somebody to ask.
- A question to a role keeps the asker's numbers, as in [note 180](180-files-between-colleagues.md).
- Each time the asker's own file goes to the same reader it counts as a new version, changed or not.
- A question asked with a deadline that passes while Daoris is closed comes back as not taken in time.

## Where it is held

- [The host test](../../tests/Daoris.Host.Tests/BetweenConversationsTests.cs) opens both conversations as the person does. Two questions
  wait behind the other one's own work, Daoris closes and opens, two answers come back, the asker sends its own draft with the
  file it was given and gets a revised file. It compares every byte, number and sender, counts the answers and lets the other
  conversation go on alone.
- [The runtime tests](../../tests/Daoris.Runtime.Tests/HandingTests.cs) hold the numbers, the order over a restart (with one that had
  not left yet), the person's file in between and the receipts. [Those for colleagues](../../tests/Daoris.Runtime.Tests/ColleagueTests.cs) hold the failed start and the
  stopped session.

The agents in these tests are scripted. See the [desktop run](208-a-report-after-restart.md) for two real models working with three files of the same name.
