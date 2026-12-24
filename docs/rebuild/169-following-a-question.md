# 169. Following a question

The person says something once to one companion. That one asks another in a second project, asks on, has a helper count something and waits
for a reviewer. All of it was on record, and little of it could be followed from where the person had spoken. This serves goals 1, 2, 4, 6 and
8 in [the purpose](../purpose.md). It gives what is asked the same account that [parts of the work](149-following-what-you-gave-away.md) have.

## What was missing

| | In the conversation that asked | Beside it | In the conversation that was asked |
| --- | --- | --- | --- |
| [A question](118-asking-a-colleague.md) to a role or a companion | A tool line, *used ask*. The answer came as a block of its own | Nothing | The question, without who asked |
| A colleague brought in for it | The same | Under *Who is on it*, without what for | The brief, without a way back |
| A helper on a part | A card | Under *Who is on it*, and as a step over the box | The brief, without a way back |
| A question that nobody took | A sentence in English, written for the agent | Nothing | |
| Somebody further down who waits for the person | Nothing | Nothing | Their question |

## One row for each

The one that asks and the one that answers each record their own side. [Exchanges](../../src/Daoris.Views/Exchanges.cs) reads both off the
facts and makes one row of them, `exchange/{key}`. The key is the question's number, or the session that was started for it. The row says:

- who asked, whom or which role, and whether it is a helper on part of the work;
- in `text` what it was about, in `detail` and `signal` how it stands, in `latest` what came back;
- three lines of the record: where it was asked, where it came in, where the answer came back;
- `after`, the first one between the same two when this one goes on from it, and `in`, what its asker had been asked when they asked this.

A page gets the rows that begin in its conversation or its task, those that came in there, and all that came of either, under the group
`exchanges`. The projection reads the existing session facts, including the origin of a [follow-up](168-asking-on.md).

How it stands follows whoever has it. While somebody they asked in turn waits for the person, that one speaks for the whole line, as a part does
for its request. Without an answer the row says which way it ended: nobody took it in time, whoever had it stopped, could not, or ended
without saying anything. When the one who asked is through first, it is no longer needed and is no failure.

## Where the person sees it

**In the conversation**, at the moment it was asked, stands one line: *Wren asked Moss*, the question, the project if it is another one, how it stands
and how long it took. It opens on the answer and on what had to be asked to get it. The answer keeps its own line where the agent read it,
since that is where the agent went on, and each leads to the other. A finished turn folds both away: *asked 2 questions, got 2 replies*. One
that is still out, failed or waits for the person stays in sight.

**Over the box** stands what is still out. One question is told by whom and what for, several by whom they wait for, and with parts of the work
among them by the count. What waits for the person comes first, from the one who asks it. Its button opens the answer beside the page, however
far down the line they are, and everyone above them goes on.

**In the column** *Given to others* has the parts and the questions in the order they went out. What was asked on, or on the way to an
answer, is under the one it belongs to. With more than four answers the latest three stay and the others fold behind one line. *Who is on it* no
longer repeats somebody who was brought in for an answer.

**Where it came in** the question says who asked. Their name, the line's menu and *Related* lead back to the very line.

A companion goes by their name in all of these places, a role by the role while nobody in particular has it, and a helper by the model it runs on.
A conversation that asked nobody shows none of it.

A task's page has the same column for what its agents asked, and its story names who asked a colleague.

## What was not chosen

- **A page for questions between companions.** What was asked matters to the work it was asked for. Everything that waits for the person is on Home already.
- **The whole exchange copied into the asker's page.** The answer is there in full. How it was found is one press away, where it happened.
- **A mark on the asker in the list at the left while somebody they asked by name waits.** That conversation is in the list itself, with the mark.
  Somebody who was started for the question has no line there, so the asker's own line says it.

## What it does not do yet

- Questions to the same live conversation stay together. A follow-up to a finished colleague is linked by the new conversation's origin.
  Asking the same person independently again gives a separate line.
- A permission that somebody asked by name needs is answered in their own conversation. The bar leads there.
- An answer is cut at 4,000 characters in the row. The line it came in on has all of it.
- When an agent asks before it has said a word, that turn's returned lines stay above its name and are not folded.

## Evidence

[ExchangeTests](../../tests/Daoris.Views.Tests/ExchangeTests.cs) run real sessions against each other: asked and answered, asked on, asked back, a
person needed down the line, taken up again after a stop, and every way of ending without an answer. The first failed before there was a row.
[company.test.ts](../../src/Daoris.Page/company.test.ts) reads the four places in English and Chinese, and a plain conversation that shows nothing.
The gallery states `asked` and `asked-there` are the two sides, with a title too long for its line and an asker in no project. The check of the first
answers the question from the bar, follows one to where it was answered and comes back, in the wide and the narrow window.
