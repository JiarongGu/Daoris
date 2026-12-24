# 118. Asking a colleague

An agent writing a notice ought to be able to ask someone who knows the place and get on with
the rest. It should not need a repository or a new task to find out one fact. This serves
[goals 1, 3 and 4](../purpose.md).

## Two ways to get help

- `ask` addresses a role or a session. The runtime uses an available listener first. Where the
  role can delegate the work, it can bring in a colleague with that role's own settings. A named
  deadline also allows waiting for someone to come on duty. If nobody can take it and no wait was
  requested, the caller learns that at once and hears whom it can try.
  With a `companion` beside the role it asks [that one themself](156-usual-companions.md), and nobody else who has the role.
  An answer names the session that gave it. Asked by that, [the same one goes on](168-asking-on.md) with all that was said.
  [Files go along](180-files-between-colleagues.md) by their names and can come back with the answer.
- `helper.start` gives a helper a brief under the caller's role in the same folder. The caller can
  use the makers in its casting. A piece with an independent result and its own task still uses
  [`split`](135-rooms-and-replies.md), including when the person is talking directly to one agent.

Both are [built-in doors](../../src/Daoris.Configuration/BuiltIn.json) and use the same permission
rules as the other doors. A reader checks a result independently. A helper cannot turn an independent
reading into a conversation with the writer.

## Coming back

The runtime already keeps questions, parentage and replies. [Question](../../src/Daoris.Runtime/Question.cs)
selects the recipient there. It follows outstanding dependencies before putting someone else to work.
Two sessions cannot wait on one another. The person who asked can still clarify the question.
The caller may keep working or end its turn while it waits. A reply, an interruption or the word that
there was no answer comes back through the session record. A restart picks that up at the same place, and
[a question nobody had read yet](205-between-conversations.md) is asked again.
Another model that goes on in the same conversation is told [what is still out](171-taking-over.md) and gets the answers.

The person [follows each question and each helper](169-following-a-question.md) from the conversation that
asked: whom, what for, how it stands and what came back. The one that was asked says who asked, and leads
back. A change of maker inside the same conversation shows the latest handover from the task story in
the task's side panel. Opening the conversation leads
to its whole history. [The next writer and the reader](121-sources-in-a-handover.md) can use the
answers without asking for them again.
