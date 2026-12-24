# 173. The same companion on another model

A companion can go on with another model in the middle of a conversation. The person asks for it, the agent does, or an account runs out.
[The runtime](41-runtime.md) has done this for long, across makers too, with the conversation kept. What the person saw of it was a menu line,
*Hand over*, which acted at once, and afterwards a line that read as if the work had gone to somebody else. It did not say who would be asked, what
would go along, or whom the conversation waited for. This serves goals 1, 4, 5, 6 and 8 in [the purpose](../purpose.md).

## Two different things

| | Who works | Where |
|---|---|---|
| **Go on with another model** | The same companion, in the same role | This conversation |
| **Give it to somebody else** ([split](59-handover.md)) | Somebody else, on a part of it | Their own conversation. The result comes back here |

*Hand over* and 交接 could mean either. The words for the first now speak of the model and never of another agent. The second keeps the word for giving.

## The window

A model of one's own choice is picked [under the box](195-live-choice.md). From that list one line leads to this window, which is about the role's order, and
nothing changes before its button is pressed. It has, in the order a person asks:

1. **Who stays.** The companion's face and name, the model at work, and how the conversation stands. An agent without a name is told by its role.
2. **Who is asked next.** The models the role names in `next`, in that order, each with what is known: its account is ready, it is the one at work, or
   why it cannot. Where nothing is known, nothing is claimed.
3. **What goes along and what stays behind.** The parts that are on record lead to where they can be read.
4. **The changes so far.** Each with its direction, what came of it, why, and when. A line leads to its place in the conversation. A change of effort is not
   among them.
5. **Ways that look alike.** Picking a model oneself leads back to [the list](195-live-choice.md), and [a new direction](92-branches.md) tries one without
   touching this conversation. Giving a part to somebody else opens that form. The order is
   changed in the role's settings.

The runtime tries the list from the top unless the person [names a target](194-directed-move.md). Whether the whole conversation fits, and whether the
account still works, is only known then, and the window says so.

When it cannot be asked for now, the button is closed and the reason stands beside it: a permission is waiting, a turn is under way, the conversation has
ended, or no model has worked there yet. For a turn under way there is also *Interrupt*. A refusal by the runtime stays in the window.

## While it waits

Between the request and the first sign of the next model nobody is at work. The conversation used to say *Starting* there, under the next
model's name. Now it says **Waiting for Meadow · Summer to take over**, in the header, the list and the conversation. If that one fails, it says
who could not and to whom the conversation goes back. The name is the one in the runtime's record. Until the next model reports, the reading of
[the context](126-context-beside-the-model.md) is hidden, because it belonged to the one before. Where [only the effort changes](202-changing-effort.md), nobody
is waited for and the reading stays.

A wait for a limit is not a change of model. Its line says who goes on *then*, and never that somebody has taken over.

## Which way a change went

The record of a change that failed runs backwards: from the one that could not take it to the one that goes on. A person knows it by what was asked for. So the
line and the window say *Orchard → Brook*, did not take it, back on Orchard, and why. The record itself is not touched. A change after a failure has words of its
own and no longer reads as a limit.

## Where it comes from

Both routes read the same record of moves. The window keeps an unconfirmed choice only while it is open.

- `Handover` in [Voice.cs](../../src/Daoris.Views/Voice.cs) tells one change. `Awaited` is whom the conversation waits for. The header uses it from
  `session.moved` until a turn has run or ended, or the conversation closes. An [effort taken in place](199-effort-in-place.md) has nobody to wait for.
- `Relays` on the page's row lists every change of the conversations on that page, with the line each stands on. The window needs them all, and
  the page loads only the latest lines.
- [relaying.ts](../../src/Daoris.Page/src/core/relaying.ts) reads the order from the role's settings at the conversation's place, and the accounts from the
  row the page already holds. [The window](../../src/Daoris.Page/src/organisms/relaying.tsx) puts it together. `RelayDialog` in
  [the components](../../src/Daoris.UI/src/operations/README.md) draws it and knows nothing of Daoris.
- The press is `move`, as before. Without a payload it asks for the next in order, through `ask` in [pressing.ts](../../src/Daoris.Page/src/core/pressing.ts), which compacting uses too.

## What was not chosen

- **A forecast of who will take over.** Fit and account are settled by the runtime at the moment of asking.
- **A note to the next model.** It reads the conversation. What it should know can be said there before the change, and the person sees it too.

## What it does not do yet

- The order shown is today's setting. A conversation that is open may still go by the order it was opened with. The window says so beside the way to change it.
- In [a chat of several](152-several-in-one-chat.md), the header's menu is about the one it began with. For anyone else, *Team* opens the
  list, and so does [the line under the box](202-changing-effort.md#a-chat-of-several).
- Why a model could not take over is told in the words the runtime or the provider gave, in their language.
- The files are said to stay where they are. The window does not check whether another maker can open that folder.

## Where it is held

[The Views tests](../../tests/Daoris.Views.Tests/StreamTests.cs) follow a change through waiting, failing and going back, and list the changes on a page that has not
read back to them. [The page tests](../../src/Daoris.Page/relaying.test.ts) hold the direction, the wait for a limit, accounts, the window's contents, one press and
each reason it is closed. The gallery has `relay` and `relay-waiting`.
