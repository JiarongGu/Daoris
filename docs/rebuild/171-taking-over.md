# 171. Taking over work that is under way

An agent asks a colleague, starts a helper and hands a part to somebody else. Then its model changes: the person picks another one, the agent
hands over, an account runs out or a provider stops answering. What was asked is still being answered. Whoever goes on ought to know who has
what, get every answer and ask nobody twice. This serves goals 1, 4, 5, 6 and 8 in [the purpose](../purpose.md) and goes on from
[handing work on](59-handover.md) and [asking a colleague](118-asking-a-colleague.md).

## What was missing

Questions, helpers and parts belong to the session, and a change of model inside it keeps the session. So answers did come to the next model, and
the colleague could be asked on. Three things were wrong all the same:

| What happened | What it led to |
|---|---|
| The next model's first input was `continue`, or the note of the one before | Nothing told it what was still out. It had to work that out from old tool calls, and could ask again or wait for something that had come |
| An agent on duty was asked something, looked into half of it and called `hand_over` | Its last words went out as the answer. The one who took over found out the rest, and nobody was waiting for it any more |
| The same, with no other model able to take over | The same, though the agent was told to finish the work itself |

A [new session for the same work](121-sources-in-a-handover.md) was already told what is still out. This gives a change inside a session the same.

## When to take a turn

Changing the model while a conversation is waiting for a colleague keeps the wait. A reply or a message from
the person gives the new model its first turn. In a live exhibition-planning conversation, sending an extra
`continue` on the change had caused a lookup by the wrong kind of number and two sleeps totalling 45 seconds.
The answer was already waiting. An interrupted turn, or work deliberately handed over by an agent, still
calls for an immediate continuation.

The immediate receipt for `ask` tells the caller what the number identifies and how to receive the answer.
The session record keeps the number as before. The first model to try a follow-up had slept inside its turn,
which left an answer queued until the turn ended. An agent can finish independent work before it yields.

## What the next one is told

It stands after its first input, whatever that is: the note of the one before, an answer, or something the person says.

```text
continue

[Another agent, claude/opus, worked on this until now. You go on in its place, and this is how things stand.]

[Still out]
- session 63, your question to reviewer: Does it hold?
- session 70, your helper: Count the boards.
- any part handed out with split whose result does not stand above
Each comes back here by itself, as a message to you. Do not ask for it, start it or hand it out again. Do what does not depend on it, then end your turn.

[Already back]
- Answer to 58 (for more, ask session "58")
Each is given to you next, one a turn.

[Someone waits for your answer]
Can the shelf stand by the window?
The last words of your turn are that answer, unless something asked for it is still out: then those of the turn that has it.
```

Only the parts that apply are there, and nothing is added where nothing is out and nobody waits. The numbers are the ones the answers arrive
under. A request is shortened to 200 characters, since the whole call stands in the conversation.

It is told once, to a model that did not have the turn before: another provider or another model. An account or an effort makes no other agent of
it. A summary made by another model on the way is no turn of the work.

## Who gives the answer

A question belongs to whoever has it in hand. While its turn ends with an accepted `hand_over`, the question stays with the session. The next model
answers it, and what that one asks for it in turn is [waited for](118-asking-a-colleague.md) as before. Where no other model can take over, the agent
that wanted to hand over goes on with the question itself. The one who asked gets one answer, at the end.

If neither can go on, the session stops with its reason and the asker hears that whoever it asked has stopped, as it always did.

## How it works

[Relay](../../src/Daoris.Runtime/Relay.cs) reads the account off the session's record as the turn starts. `turn.started` keeps it in
`underway`. A replay gives the model the same words. They are no part of the entry's own text, so the page and a later writer get what was
said, without a list that is out of date. A [branch](92-branches.md) leaves them behind: what is out belongs to the first conversation.

The runtime knows which questions and helpers are open. Parts belong to [Work](49-layer-5.md), which the runtime does not ask. So it only recalls that
parts were handed out. Work tells with each result which ones are still out, and refuses the same request handed out twice.

## What was not chosen

- **Having the agent before write it down.** An account that ran out or a program that died writes nothing, and what it wrote would be old by the
  time an answer comes.
- **Putting it into the hand-over note.** That note goes along to a later session, where the list would be wrong.
- **Asking the same questions again for the next model.** The colleague is at work, and its answer comes to the session.

## What it does not do yet

- Going on with the same model after a restart is not told. It has its own calls in the conversation.
- The person does not see the account as such. The rows [over the box and beside the page](169-following-a-question.md) show the same questions
  and helpers from the record.
- [What fills the window](131-context-details.md) counts these words with the input they stand under.

## Where it is held

[The runtime tests](../../tests/Daoris.Runtime.Tests/RelayTests.cs) hold a person's change with a question and a helper out, and a question in hand
through `hand_over`, with and without somebody to take over. [The host test](../../tests/Daoris.Host.Tests/TakingOverTests.cs) has a question
and a part out, restarts, changes the model and lets both come back. The agents in them are scripted: they prove what each was told and given, not
what a model makes of it.
