# Daybook: a service without a window

A service holds a handle on Daoris's kernel and does its work through messages. This one shows the four things a service can do there. It
brings no panel: Settings shows one line of it, and everything else happens in conversations and in a folder.

| | What it does | Where in `Daybook.cs` |
| --- | --- | --- |
| Intercept | adds your note to each new conversation before the runtime reads it | `InterceptAsync` |
| Follow | reads what every conversation handed back, from the beginning of the record | `JoinAsync`, `FollowAsync` |
| Take | answers `act.daybook@1`: what is finished and not on a page yet | `AnswerAsync` |
| Schedule | sends itself a message that comes later, then writes the page | `WriteAsync`, `NextAsync` |

It reaches files through HAL (`HalClient`), so its reads and writes pass the same gate and record as everyone's.

| File | What it is |
| --- | --- |
| `Daybook.cs` | The service. |
| `tests/` | The service on a real kernel with the real HAL. `Bench.cs` plays the runtime and the person. No host is needed. |

## Run it

In the Daoris repository:

```sh
dotnet test examples/extensions/Daoris.Example.Daybook/tests
```

Anywhere else, copy this folder and [Extension.props](../Extension.props) side by side, and give the version of the packages and the
folder that holds them ([how to make them](../../../docs/rebuild/140-packages.md)):

```sh
dotnet test Daoris.Example.Daybook/tests -p:DaorisVersion=<version> -p:RestoreAdditionalProjectSources=<folder>
```

You need the .NET 10 SDK, and Windows for the tests. The service uses `Daoris.Extension.Services` for its handle, `Daoris.Hal.Protocol` for files
and `Daoris.Runtime.Facts` to read what conversations tell. The tests add `Daoris.Hal.Service` and `Daoris.Hal.Windows`.

## Use it in Daoris

```sh
dotnet build Daoris.Example.Daybook -p:DaorisVersion=<version> -p:RestoreAdditionalProjectSources=<folder>
daoris-host extension install Daoris.Example.Daybook/bin/Debug/net10.0
```

Built from packages, that folder holds the service alone. It runs on the host's own kernel and contracts, so build with the version your
Daoris was built from. Write `daybook/daybook.json` in Daoris's home, then start Daoris again:

```json
{ "note": "Answer in Dutch.", "every": "01:00:00" }
```

Settings then shows *0 finished since the last page.* beside the extension. From there each new conversation starts with the note, and
every hour what was finished goes on a page in the same folder. A changed note counts from the next conversation, a changed interval after
the next page or start.

To let a role ask it, declare a door over the kind it serves and give it to that role:

```json
"doors": { "daybook": { "kind": "act.daybook@1", "is": "tool", "input": { "type": "object" } } },
"roles": { "clerk": { "doors": { "daybook": "allow" } } }
```

`daoris-host extension remove Daoris.Example.Daybook` takes it away from the next start. Its folder stays yours.

## What yours has to keep

- **Declare what is yours in `Member`.** Nobody else may send your publications, and nobody else may declare the kinds you serve. A name or
  kind already in use leaves your service out, and Settings says why.
- **Join your groups in `OpenAsync` and read in the task it returns.** Daoris does not wait for that before it shows the window, so a
  conversation started before your interceptor stands goes past it. A rule that must always hold is a
  [permission rule](../../../docs/rebuild/39-configuration.md), not an interceptor.
- **Let the first loop that fails end all of them.** Daoris then opens the service again with a new handle. A loop that dies quietly is not noticed.
- **Keep what you know in the record.** `OpenAsync` can run again at any time. Daybook replays what was finished and what it wrote, and
  has no state file.
- **Commit what belongs together in one `Unit`.** The page's fact, the next reminder and the end of this one happen together or not at all.
  The file is written before that. If Daoris stops between the two, the same lines come on the next page as well.
- **Set your reminder at each opening.** A message for later ends with the opening that sent it.
- **Give each kind of waiting a group of its own.** `GiveBack` holds a message until later, and it still counts against its group's `limit`.
  With one group of limit 1 for both, a page that could not be written would hold up every answer.

## The kernel by itself

`tests/Bench.cs` is also the shortest program around the kernel. `Daoris.Kernel` needs nothing else of Daoris and brings only SQLite.
Whoever opens it gives the store, the clock and the services:

```csharp
Service shop = new("shop", ["shop.sold@1"], ["shop.order@1"], []), buyer = new("buyer", [], [], []);
using var store = new SqliteStore("record.db");
await using var kernel = Microkernel.Open(store, TimeProvider.System, Charter.Of(buyer.After([shop])), TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(30));
var handle = kernel.Attach(kernel.Members[0]);   // the shop: members stand in the order of the charter
```

Messages, permissions, groups, interception and scheduling all work there as they do in Daoris. For files and programs add
`Daoris.Hal.Service` with a platform such as `Daoris.Hal.Windows`, as the bench does. What a conversation, a role or a project is belongs
to the runtime and its configuration, which the kernel does not know.
