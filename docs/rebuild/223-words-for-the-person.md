# 223. What a conversation says outside its own page

The list, Home and the panel beside a conversation show its last words. The box shows what still waits. A person reads
these to know how far the work is, often without opening it. This serves goals 1 and 6 of [the purpose](../purpose.md).

## What happened

In a real window a person asked one agent, who handed parts to two projects and put the answers together. While that
went on, Home showed *Work handed out from this conversation has come back. Tell the person …* and *To have it go on …*.
While the agent read files and ran commands, it showed long stretches of what the tools returned.

An entry of a conversation is written for the agent that reads it. [The session header](../../src/Daoris.Views/SessionHeader.cs)
took the newest entry, whatever it was, and left out a few kinds. The conversation's own page already showed each return as
the result it brought ([note 135](135-rooms-and-replies.md)), and a question between agents already kept the runtime's
words apart from the answer. The header asked neither.

## What is shown

What an entry is and who sent it decide. Its wording never does, so a new sentence for the agent cannot leak.

| Entry | As the last words | While it waits, over the box |
|---|---|---|
| The person's or an agent's words | as said | as said |
| A question or an agent's message with files | the words, without the list of files put after them | the same |
| Words that Work passes on for somebody | that person's or agent's own words | the same |
| A return from work handed out | the result, as it stood when it was sent | the same |
| A return without a result | nothing | the title of the part |
| An answer from a colleague or helper | the answer, without the line that says whose it is | the same |
| Nobody answered | nothing: the card of that question says why | whose it is |
| Work's word that something an answer went by has changed | nothing | that this is what it tells |
| What a conversation began with | nothing: it is the title | the words |
| A task's brief, which also says how to hand back | nothing: the task has its title | the title of the task |
| Work's own words to the agent, *continue*, a retry | nothing | whose it is |
| A thought, a summary, what a tool returned | nothing | does not wait |

- *Nothing* means that the last words before it stay. A tool at work no longer takes the place of what the agent said,
  and a new turn does not empty the line.
- Words the person changes read as changed, also where a file had been sent without any. Words they take back are gone, and
  what stood before them is back.
- A session writes one result of a part, and that result comes back once. When the person takes back something it went by,
  Work tells the agent. That is no second return, so it neither brings the old answer up again nor moves the link to it.
- In a chat of several, the words said last stand, not the last words of whoever did something last.

The conversation's page keeps every line, and what each act took and gave opens there.

## One source each

- [`WorkMessages`](../../src/Daoris.Views/WorkMessages.cs) keeps what each of Work's messages holds for a person, by the
  call that carried it. The page, the link from a part to its line, the last words and the box all ask it. A call that
  failed goes out again under another name, and it follows by the same rule as the board.
- [`Board.PassedOn`](../../src/Packages/Daoris.Work.Facts/Conversations.cs) reads somebody's words from the notes on the
  task that the message was made of. The message can hold more, such as what is still out, and naming the person as its
  author does not tell the two apart.
- [`Exchanges.Answer`](../../src/Daoris.Views/Exchanges.cs) says what came of a question. It knows an answer from the
  runtime's word that there is none, by the facts.
- The header keeps the readable words it was told, and both the last words and the box read from them. The page names the
  sender where no words came.

## Not chosen

- **Leave out sentences by their beginning.** Work's words change, and an agent can quote them.
- **Mark in the record which words are whose.** The notes and results on record say it already, and conversations from
  before this change read right too.
- **Show only what agents say.** The person's newest message and a result that just arrived are the news.
- **Leave out of the box what has no words.** It does wait, and a message sent now is read after it.

## Orca

[Its feed](../entries/orca-index.md) has rows with the last message, which the session row took up early. Work that comes
back through a service has no counterpart there, so nothing more was taken.

## Evidence

Each was seen to fail first, for the fault above.

- [DirectHandOutTests](../../tests/Daoris.Views.Tests/DirectHandOutTests.cs): returns with and without a result and after a
  failed call, a change of what an answer went by, a thought, a tool's output, a notice of Work's, *continue*, a task's
  brief, and words changed or taken back. For words passed on, Work itself writes the message.
- [ExchangeTests](../../tests/Daoris.Views.Tests/ExchangeTests.cs): a question with a file, an answer, and the four ways to
  get none.
- [window.test](../../src/Daoris.Page/window.test.ts): a waiting line without words names its sender, in both languages.

Through the host with scripted agents, the row was read while the agent held the return: the last words were the result.

The desktop run also exposed 40 progress frames reported as unreadable replies. The Claude driver now recognises
them (note 42). Replaying the 40 frames left the turn unchanged and produced no diagnostics.

## Limits

- On its own page, a conversation still shows in full what Work tells its agent of a part that stands still, and a task's
  writer what Work tells it.
- The host checks use scripted agents. The live window that first showed the problem ran the earlier build.
