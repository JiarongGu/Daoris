# 152. Several companions in one chat

A person wants to hear what each of their companions thinks of the same thing, and then go on with one of them, or with some.
They have worked with the person for months in different places, so their views differ. This serves goals 1, 4, 5, 6 and 8 in
[the purpose](../purpose.md) and goes on from [companions](151-companions.md).

## What was missing

| What there was | What it gives | Why it is not this |
|---|---|---|
| A conversation | One agent, in one role | A second view needs a second conversation, and the person carries the words between them |
| [A branch](92-branches.md) | Another direction with everything said so far | It is one voice again, and it has already read the first answer |
| [A question to a colleague](118-asking-a-colleague.md) | An agent hears one other agent | The person hears a report of it, and who is asked is the agent's choice |
| [Work for the team](106-members.md) | Several at work on a request | Every sentence becomes a task with a result to hand back |

## One chat, a session for each

Everyone in a chat has a session of their own: their role and its permissions, their maker, their instructions and lessons, and
their own window. The first of these sessions is the chat. The others name it in `Requested.Circle` and work in its place and
folder. Folding that fact adds each new session id to the first session's list. This lets a direct exchange skip the search for
other speakers and a group exchange read only the sessions at that table. A chat can start without a project or task.

The person presses once. [Circle](../../src/Daoris.Runtime/Circle.cs) commits the requests together and answers the send
when it has their receipts. Each request has a key because [the kernel ends requests without one](36-microkernel.md) at a
restart.

The receipts outlast the run that asked for them. After a quit, a power cut or a sleep longer than the lease, the runtime reads
the person's request again. It [rejoins](43-once.md) all the calls by the original request sequence and recipient index.
If the first key is absent the round has yet to go out. Sending requires the current receipt, so a reader waking up after
losing the lease cannot race its successor. Checking the recipients again after a send used to report that nobody had
the words when everybody did. [The charter](39-configuration.md) lets the runtime take over
what its own last run asked and is still open. A quit answers a press already on record as unsettled, so the next window asks what
became of it.

Where some take the words and others cannot, the reply names the others in `to` and `bring`, as the request did. The page leaves
the words in the box for those alone. The next press is a new message to them, and nobody else hears it twice.
If the person has already begun the next message, that message keeps its own recipients. The first waits beside
the box and comes back addressed to whoever missed it.

The start of the chat and the invitations share the same queue until the first session is in the table. Otherwise a guest could reach the folder
before the runtime knew whose it was. If quitting interrupts the folder lookup, the invitation goes back for the next start. The interrupted
lookup used to be taken for a refusal, leaving one colleague out after a restart. A stop or interrupt of a speaker already
there reaches that speaker even while later words wait behind a guest's folder lookup.

| Press | Fields | Who hears it |
|---|---|---|
| `home` `start` | as before, and `others: [{ companion, role }]` | the one it starts and each of the others |
| `session/<chat>` `send` | `text`, `to: [session, …]`, `bring: [{ companion, role }, …]` | those in `to`, and those in `bring`, who join with these words |
| `session/<chat>` `send` | `text` alone | the session the chat began with, as ever |

A press that names someone unknown, someone who is there already or someone who cannot take words now is refused, and says who.
Nobody hears it then. Once the [opening](231-opening-a-group.md) has committed, a failed invitation leaves the chat in place.
The reply names whoever could not join. Only the person speaks to several.

## What each of them hears

- **The same words, alone.** Words for several are told to all of them from one state of the chat. Nobody is given another's
  answer to them, and each is told who else was asked and that everyone answers alone. This holds within a round.
  Inviting an absent guest again begins another round. They can hear what the others have said in the meantime.
- **What passed since, when they are called.** With the next words for one of them comes what the others said and what the
  person said to the others, each under the name of whoever said it. That is
  [Heard](../../src/Daoris.Runtime.Protocol/Heard.cs). The runtime counts these words in the receiving session's context window.
  Cutting them before that point would mark unheard words as heard. Naming one companion selects the next speaker.
  The others can hear that exchange when addressed later.
- **Nothing else.** An answer wakes nobody. Whoever is not named runs no turn, however much is said.

What one of them heard is kept with the message it came with, each line with the session and entry it is. A replay, a move to another
maker and a compaction find it there, and [a lesson can name it](153-what-changed-their-mind.md) as what changed someone's mind.

## On the page

- **The start.** [Whoever is chosen](159-who-to-talk-to.md) is named over the box, and the plus at any other companion asks them
  too. Each has a role there, at first the one they usually have at that place or last worked in. The words go to them and not
  to the team, so nothing becomes a task.
- **The chat.** It is one entry in the list with everyone's face on it. Every reply stands under the name of whoever wrote it,
  also where the same one answers twice. The person's words say whom they were for where that was not everybody.
- **A late answer** stands where it arrived. Where the person has said something else since, it shows the words it answers and
  leads back to them.
- **Whom the words are for** stands over the box. At first it is whoever was spoken to last. The person's choice stays until
  they change it. Someone who is not there can be named as well, or asked in from the menu beside the box while there is only
  one. When someone the person named cannot hear, the words stay in the box and go to nobody else. Words for several stay
  there until everyone has answered, also where the page shows one copy already. A partial delivery temporarily selects
  whoever missed the message. After retry the previous audience returns unless the person made another choice.
- **Taking back a queued message** uses its entry number for one recipient, or its common round across several sessions. Two
  messages with identical text remain distinct. Each session checks that its copy is still pending.
- **What each of them works from** is in the column beside the chat, for one of them at a time.
- **Who is still answering** is one line over the box and opens to all of them. Stop ends every turn under way. An approval or a
  question appears in the chat and is answered to the one who asked.

## What was not chosen

- **One session that plays them all.** One model with several names has read every answer before it writes the next.
  Permissions, lessons and accounts belong to a session as well.
- **Answers passed on as they come.** Each would wake the others, and those answers would wake them again.
- **A moderator that decides who speaks.** That is the person here.
- **A request with several workers.** A casual sentence would need a brief, a holder and a result.

## What it does not do yet

- What the header offers, such as compacting or moving, is for the one the chat began with. Whoever else is there has it in the
  *Team* column, and [the line under the box](202-changing-effort.md#a-chat-of-several) is about whoever the words are for.
- A new direction leaves from that one's lines alone.
- Words changed after another has heard them are not told to that one again.
- Words that wait for one of them can be taken back where they stand, and not changed there.
- Only companions named in Settings can join. A role without a name can only be the first.
- Joining means the session has taken the opening words. Its model may still fail to run. The chat shows that separately for each speaker.

## Where it is held

[The host tests](../../tests/Daoris.Host.Tests/CircleTests.cs) follow a chat with and without a project through independent
answers, a late one, a restart, a second question to both, someone who joins later, presses that must reach nobody, a quit
right after Send and one while somebody has yet to answer. Their agents are scripted: they prove what each was given, not how a
model answers. [The runtime tests](../../tests/Daoris.Runtime.Tests/VerbTests.cs) cut the power after every commit of a send, sleep
past the lease and send again to the one who was missed. [The page tests](../../src/Daoris.Page/circle.test.ts) hold whom the
words go to, whose each line is, what a partial send leaves in the box and the start with several. The gallery has the chat as
`circle`.
