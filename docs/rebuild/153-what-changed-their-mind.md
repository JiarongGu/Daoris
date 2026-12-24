# 153. What changed their mind

Someone comes home tired and glad that something is finished. One companion says to rest. Another says that this moment comes only
once, and the first one sees that they could have been glad together first. Months later, in another project, another role and on
another model, she still knows better. She should also be able to say what changed her mind and who said it. This serves goals 4,
5, 6 and 9 in [the purpose](../purpose.md) and goes on from [learning](61-learning.md), [companions](151-companions.md) and
[several in one chat](152-several-in-one-chat.md).

## What was missing

A companion could already keep a lesson of her own, and it went with her. It held her conclusion and her reason. What had been
said was only in the conversation, and the lesson named no line of it.

| Asked later | What the lesson could tell |
|---|---|
| Whose words were these? | Only what she wrote in her reason, which nobody checked |
| Which time was meant, where the same words were said twice? | Nothing |
| What had been said just before? | The conversation's number, which an agent in another project could not read |
| What did she think before she corrected it? | The older lesson, only in the project where it was recorded |

An agent's words that reached another one in a chat had also lost which line they were. They arrived as a name and a text.

## A lesson names the lines it came from

`learn` takes `quotes`: one passage or several, each with its words in `text`, its place in `line`, or both.

```json
{ "audience": "companion", "text": "Ask first whether we want to be glad for a moment.", "why": "I had only thought of rest.",
  "quotes": [ { "text": "This moment comes only once" }, { "text": "finally done", "line": "session/70/entry/2" } ] }
```

- **Who said it is read off the record.** Whoever quotes gives no name. Work finds the line and writes down the session, the
  number of the entry there, its place in the record, the time, and the companion with the name they had then
  ([Quote](../../src/Daoris.Runtime.Protocol/Lesson.cs)).
- **A line is a session and an entry number.** Two lines with the same words are two. Words that fit more than one are refused,
  and the refusal lists each `line` with who said it, when and after what. The person's words to several at once are one line,
  though each of them has a copy.
- **Only what reached her.** An agent can quote what was said to it, what it said, and what it was told that others said. An
  answer she has not heard yet is no reason of hers. The person has read the whole chat and can quote any of it.
- **Exactly as it was said.** A passage the person answers stands quoted above their words and is not taken for theirs. Words
  changed or taken back before an agent read them cannot be quoted. In [a new direction](92-branches.md) the lines from before it
  are still the first ones.
- **Quoting the person makes no rule.** The lesson stays the experience of whoever recorded it.

A correction without `quotes` keeps where the lesson came from. One with `quotes` rests on those, which can be earlier ones, new
ones or both. Letting a lesson go can name what was said that ended it. Each version keeps its own.

## Wherever she goes

A companion's lesson is given to her with the passages under it, each under *You*, *The person* or the name of whoever said it,
with the day. The text says that agent experience is to be weighed and that the current request comes first, as before.

To read more she calls `record` with `{"lesson":"182"}`. Any version leads to all of them, newest first. Each brings `around`: up
to three lines before and after every quoted one, as she had heard them when she recorded it, with `quoted` on those the lesson
names. She can do this from any project and role. `kind` `lessons` lists her own from elsewhere too.

What a companion learned for herself is hers. Another agent no longer finds it in the record of the place it was learned in, and
an independent reader never did. Two who were in the same chat can keep opposite lessons from the same words, and neither is given
the other's. What is meant for everyone is recorded for the role or the project.

## On the page

- **From a line.** The menu of any line in a conversation has *Remember what came of this*. It opens the form beside the chat with
  the words and whose they are. More lines can be added from their own menus. Each can be cut down to the words that mattered.
- **Whose it is.** Beside a chat of several, the column shows what one of them works from and has a choice of whom. A lesson that
  was begun goes to whoever is chosen when it is added.
- **Reading back.** A lesson says after whose words it came. Its story shows the passages, and each leads back to its line in the
  chat.
- **Putting it right.** A conversation without a task now shows all that was learned for whoever works there, with *Correct* and
  *Withdraw* as on a task. What was replaced or let go stays readable below.

## What was not chosen

- **A memory of its own.** A lesson already has an author, a reason, versions and a way to every start. It needed its source.
- **A copy of the conversation in the lesson.** The record has it. `around` is read from there and nothing more is stored.
- **A score for how much a sentence mattered**, or a lesson made by itself from a chat. Only the one whose mind it is can say
  that.
- **Rules for a character.** How she speaks next time is her judgement with this in front of her.

## What it does not do yet

- The brief of a task and the words that Work passes on, such as a redirect or a colleague's answer, are no lines to quote. What
  was said in the session of the task's writer is.
- The page cannot change which lines a correction rests on. The agent can, and so can a press with `quotes`.
- A quotation proves what was said and that it had reached her. It does not prove that it changed a model's answer.
- The console prints a lesson without its quotations.

Lines that others heard now carry their session and entry. A record with a chat of several from a build before this is not
supported ([compatible builds](../entries/compatible-builds.md)).

## Where it is held

[Lines](../../src/Daoris.Work/Lines.cs) folds what was said and heard and finds a quotation.
[Learning](../../src/Daoris.Work.Service/Learning.cs) records it. [The host test](../../tests/Daoris.Host.Tests/OriginTests.cs)
follows two companions through one evening, words said twice, three months, another project, role and maker, a correction and a
withdrawal. [The Work tests](../../tests/Daoris.Work.Tests/OriginTests.cs) hold what may be quoted and who may read it. [The page
tests](../../src/Daoris.Page/circle.test.ts) hold what a chosen line becomes and where it leads back. The gallery has it as
`learned`. All agents in them are scripted.
