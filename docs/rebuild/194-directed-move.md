# 194. Going on with the model a person names

A person who wants another model in the middle of a conversation could only ask for *the next one* in the role's list ([note 173](173-another-model.md)).
Any other model meant a new direction, so another conversation. Raising the effort for one hard question meant that too. Now the person names who goes on: another
model, another maker, another account or only another effort. It stays the same session. This serves goals 1, 4, 5, 6 and 8 of [the purpose](../purpose.md).

## The press

The press is still `move` on the row `session/<id>`, and the request is still `session.move@1`. Both now take the cast to go on with.

| Field | Where it is left out |
|---|---|
| `provider` | Nobody is named, and the role's `next` decides as before. The three below may not stand without it |
| `model` | The named program uses its own default when its card supplies one. A program without a default needs a model |
| `effort` | The model runs at its own default |
| `account` | The runtime finds one, by the order below |

A blank field counts as left out. The window sends the whole cast it wants, so changing only the effort repeats the maker and any named model. Nothing is taken
over silently from the cast at work, except its account.

A body the host cannot read is `views.invalid`, and its text says what stood in the way: a model without its maker, a field that is not in the table, or a
value that is not text ([note 219](219-a-model-named-at-the-console.md)). A target the runtime turns down is `views.moveRefused` with the reason.

## Who is asked

Only the cast that was named. It passes the same checks as every move: its driver is here and keeps to the settings, the session's rules allow it, the conversation
fits its window, and its account is ready. For a reading that must not come from the maker it checks, that maker stays barred. The role's
`next` is not asked, so a maker the role never mentions is fine.

The account is the first of these that applies:

1. The one named. From then on the conversation is bound to it, as with an account named at the start.
2. The one the conversation is bound to, where the maker is the same.
3. The one the role is bound to, on that maker. So coming back from another maker finds the role's own account again.
4. The one at work, where the maker is the same. Another effort is no reason to change logins, even if another account has less to do.
5. Any that is ready. If the one at work is at its limit, another takes its place.

An account that is bound and cannot serve is a refusal. It is never swapped for another. An account found by 4 or 5 binds nothing.

A refusal says why, and nothing changes: no run closes, no turn is spent, and the queue stays as it is. Naming the cast already at work is refused as well.

## What happens then

| How the conversation stood | What the new cast does |
|---|---|
| It had finished its reply | It opens, and waits for the person's words |
| The person had interrupted it | The same. They stopped that turn on purpose |
| A limit or a failure had cut its turn | It goes on with that turn at once |
| The maker is out of service and the runtime is pausing | The same, without waiting for the pause to end |
| Its brief never ran because no account was free | It starts on the brief |
| It was stopped | It goes on as *Resume* would, with the new cast. The folder is held first, and what bars a resume bars this too |

*Resume* on a stopped conversation needs the maker it had. This does not. If that maker has been removed, or was never signed in again, any other
one can be named. No maker is special here, Codex included.

Where only the effort differs, the run that is open takes it itself if it can, and nothing opens or is read again ([note 199](199-effort-in-place.md)).

Any other new cast opens from the session's own entries. They hold the whole conversation, and the runtime adds the role's instructions, its doors and its helpers as for
every move ([note 41](41-runtime.md)). Files stay where they are. Messages still in the queue stay there and reach the new cast.

The choice is written in `session.moved` with `byPerson`, so it survives parking and a restart. The role's `next` still takes over by itself when the named cast
later reaches a limit or fails.

## When it does not work

| What went wrong | What the person has afterwards |
|---|---|
| The new cast never opens | The cast before it, with the reason. The next words go there |
| It opens, and dies before it has finished one turn | Another in the role's `next` if there is one. Otherwise the cast before it, which goes on with that turn |
| The cast before it does not open either | A stopped conversation with both the history and the cut turn. A third can be named |

The second row is new, and applies to a move without a name as well. A model a login may list but not use often opens without complaint and fails on the first
turn. The conversation used to end there as failed. It goes back once only, so two broken casts cannot pass it between them.

## How it is told

The record of a move is the same as for any other. Only an effort the open run took itself is marked there, with `inPlace`. The two sides of a change are named as before. Where only the effort differs, both
would have the same name, so the effort stands beside it: *Summer · high* to *Summer · low*. An effort nobody named is not guessed. `evidence.move` has
the full cast of both sides, account included.

`acts` on the row has `move` wherever a named target would be considered. That is now also a stopped conversation, one in an outage pause, and one whose
brief has never run. A press *without* a target is still refused there, so a window that offers the act there must send one.

## What was not chosen

- **A verb of its own.** Two verbs for one thing would need two guards, two receipts and two lines in the conversation. An empty body already meant *you
  choose*, and a full one means *this one*.
- **Adding the target to the role's `next`.** The choice is about this conversation. The role belongs to every conversation that uses it.
- **Filling in the effort from the cast at work.** Efforts belong to a model. *xhigh* on one is not a word on another. The window knows what is at work and can
  send it.
- **Falling back to another model when the target cannot go on.** The person asked for one. They are told why, and choose again.
- **Changing models under a running turn.** Two agents would write in one folder. The person interrupts first, or waits.

## What it does not do yet

- After an interrupt, messages that were queued go out as the next turn. The model can be changed when that turn has ended or has been interrupted.
- The cast a role starts with is not in its `next` by itself. After a move away, the runtime returns to it on its own only where `next` names it.
  The person can always name it.
- A conversation that failed or is done cannot be moved. One that no longer fits the window of the target must be shortened first, or taken to a larger one.
- An effort the maker does not know is not caught beforehand, because [the list](192-model-window.md) is not complete for every maker. The maker refuses it. The
  conversation goes back, or never changed where the open run was asked.
- Reasons are told in the words the runtime or the provider gave, in their language.

## Where it is held

- `Presses.Target` in [the host](../../src/Daoris.Host/Presses.cs) reads the fields. `DirectAsync` in
  [LimitPolicy.cs](../../src/Daoris.Runtime/LimitPolicy.cs) settles the binding, and `Candidates` in [Moves.cs](../../src/Daoris.Runtime/Moves.cs) puts the
  account at work first. `HandOver` and `GoBack` in [Limits.cs](../../src/Daoris.Runtime/Limits.cs) decide what follows.
  `Unproven` in [LimitState.cs](../../src/Daoris.Runtime/LimitState.cs) is the person's move until its cast ends a turn well.
- [The runtime tests](../../tests/Daoris.Runtime.Tests/DirectedMoveTests.cs) follow the cases above through the real runtime with scripted drivers.
- [The host tests](../../tests/Daoris.Host.Tests/TakingOverTests.cs) press the row and read the page, and [the console's](../../tests/Daoris.Host.Tests/ConsoleTests.cs)
  type it. [The Views tests](../../tests/Daoris.Views.Tests/StreamTests.cs)
  hold the words for a change of effort.
- No real account has gone through this yet.
