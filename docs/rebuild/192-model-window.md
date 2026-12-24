# 192. How much a model holds, on this account

Somebody hands a long conversation to another agent, or lets it move when an account runs out. Whether that works depends on how much the next model holds. The same
model can hold far more on one plan than on another, so a number that is right for one account cuts a conversation short on the next, or lets it run
into a wall. This serves goals 1, 4, 6 and 8 in [the purpose](../purpose.md).

## What was wrong

- **Only the card was asked before the first turn.** A driver's card knows a maker's models and no account. What the maker had listed for the account
  itself never reached a launch, a budget or a move.
- **A measurement was kept under the account's name.** When somebody else signed in under that name, the conversation went on with the window of the one before.
- **A move was judged before its account was known.** Most casts name an agent and a model, and the account is found later. By then nobody looked again at
  whether that account's model could hold the conversation.
- **The reply on the context gave a size and not whose word it was**, nor which model and effort really worked.

## Who is believed

| | Source | `windowSource` |
| --- | --- | --- |
| 1 | What the maker measured while this model worked on this account in this conversation (`Report.Fill`) | `measured` |
| 2 | What the maker listed for whoever is signed in to this account (`AccountReport.Catalog`) | `listed` |
| 3 | The driver's card (`Card.Models`) | `card` |
| 4 | Nobody. The size is unknown | none |

[`WindowReadings.SizeFor`](../../src/Packages/Daoris.Runtime.Context/WindowReadings.cs) is the one place that decides it. Preview, launch, budget, compaction, moves and
the reply on the context all ask there. A model that is listed without a size falls through to the card.

**Unknown is an answer.** Nothing is refused and nothing is shortened by itself on a guess. The maker's own overflow says it for that turn, and
[what follows from that](41-runtime.md#compaction) has not changed.

**The model that worked counts, not the one asked for.** A maker may run another one than was named, and it measures under that name. Once it said
so, the size is that model's. Where nobody knows that one, the size is unknown, and the size of the one asked for does not stand in for it.

## Nothing passes from one account to the next

Every run records the fingerprint of its account: its home, who is signed in there, and its site. A measurement keeps the fingerprint it was told under.
`AccountModels` brings the fingerprint of today together with its list, and what was told under another one does not count.

- **After a restart** nobody has read yet who is signed in, and the fingerprint names the home alone. That contradicts nothing, so what was measured
  before still holds. It ends when a different login is read there.
- **A list read since of somebody else** says nothing about an attempt that was prepared for the one before.
- **Another conversation's measurement** is not used. Each conversation learns from its own record, and replays the same.

## Before a run and after

- **At launch** the attempt has its account, and [`RunPlan`](../../src/Daoris.Runtime/RunPlan.cs) takes that account's size. `run.opened` records it as `whole`.
  `limit` stays what is left once room is kept for the answer.
- **With the first `Fill`** the measured size takes over for the budget, the next opening and the reply.
- **With an open account** the size is that of the roomiest account the cast can go to. It is unknown while one of them is, so none is ruled out unheard.
- **When work moves,** [`MovePlan`](../../src/Daoris.Runtime/Moves.cs) measures a cast twice: as it stands, and again when configuration has named its account.
  One that is too small is passed over with its reason, and the same cast is asked for with another account before the next cast has its turn.
- **A conversation that outgrew its window** needs a larger one. The same model on an account that nobody can speak for does not count as larger.

Reading an account starts the maker's program. A launch does not wait for that: it takes what is known by then.

## What a session can show

`session.context@1` answers with these, all about one agent. During a handover that is the one that comes.

| Field | Says |
| --- | --- |
| `cast` | What was asked for |
| `expects` | The model and effort the program named when it opened, with the effort it has [taken since](199-effort-in-place.md). It is no evidence of a turn |
| `ran` | The model and effort that really worked, as the maker told. None before the first turn, and an effort it left out stays unknown |
| `window`, `windowSource` | The whole window and whose word it is |
| `limit`, `compactAt` | What is left for the context, and where room is made |

`expects` and `ran` are never made one. An effort that was asked for is not one that worked.

Whether a model takes an effort is the driver's and the maker's to say. The runtime passes on what was asked and refuses nothing over `Model.Efforts`.

## Decisions

- **No new event.** The list comes with the account's reading, the measurement with `context.fill`, the model with `turn.ran`. Only `run.opened` has a new field.
- **Rather unknown than borrowed.** Where the card does not know the model either, going to an account nobody has read costs one turn without a budget. A borrowed
  size costs lines of the conversation.
- **The package knows no account book.** `Daoris.Runtime.Context` gets a fingerprint and a list. Which account a cast may use stays with
  [`ProviderAccounts`](../../src/Daoris.Runtime/ProviderAccounts.cs).
- **Live text plans nothing.** The budget is worked out for what moves a session, and not again for each of the thousands of pieces a turn can bring.

## Verification

[ModelWindowTests](../../tests/Daoris.Runtime.Tests/ModelWindowTests.cs) runs a conversation from the listed size to the measured one, over a restart, and to another login.
It moves work to an account with a smaller window, and passes over accounts that are too small.
[The package's test](../../tests/Packages/Daoris.Runtime.Context.Tests/ContextTests.cs) checks the order alone, and
[StreamTests](../../tests/Daoris.Views.Tests/StreamTests.cs) the fields of the reply.

```sh
dotnet test tests/Daoris.Runtime.Tests --filter FullyQualifiedName~ModelWindowTests
dotnet test tests/Packages/Daoris.Runtime.Context.Tests
```

## Limits

- A list is as old as the last reading of the account. A maker that changes a plan in between is believed again from the next `Fill`.
- A record from before this note has no `whole`. Its `limit` is there as before.
- A warm opening needs the fingerprint it was opened under. The first reading of who is signed in changes it, so by the code the next opening after that is a cold one.
  No test shows this yet.
