# Scribe: a program with a protocol of its own

This is a complete driver for an agent whose program speaks neither ACP nor any protocol Daoris knows. Copy the folder and
replace the program with yours. A program that speaks ACP needs [no code](../../README.md#a-program-that-speaks-acp).

| File | What it is |
| --- | --- |
| `agent/scribe.mjs` | A stand-in for the maker's program. It outlines the `.md` and `.txt` files it is told of. No model or account is behind it. |
| `Scribe.cs` | The driver: what it promises, how the program starts, and each line put into Daoris's words. |
| `tests/` | The driver with the program really running. `Bench.cs` plays Daoris's side. |

You need the .NET 10 SDK, Node on the `PATH` and Windows. The driver uses the package `Daoris.Driver` and what it brings:
`Daoris.Driver.Protocol`, `Daoris.Runtime.Protocol`, `Daoris.Hal.Calls` and `Daoris.Extension`. The tests also use `Daoris.Hal.Windows`, which starts and
ends the program as Daoris does. Neither the host nor the kernel is needed.

## Run it

In the Daoris repository:

```sh
dotnet test examples/extensions/Daoris.Example.Scribe/tests
```

Anywhere else, copy this folder and give the version of the packages and the folder that holds them
([how to make them](../../../docs/rebuild/140-packages.md)):

```sh
dotnet test Daoris.Example.Scribe/tests -p:DaorisVersion=<version> -p:RestoreAdditionalProjectSources=<folder>
```

These packages are not on nuget.org. For an editor, set the environment variable `DaorisVersion` and map `Daoris.*` to the folder in a
`nuget.config`. Use the version your Daoris
was built from. Add `--logger "console;verbosity=detailed"` to read the conversations.

## Use it in Daoris

```sh
dotnet build Daoris.Example.Scribe -p:DaorisVersion=<version>
daoris-host extension install Daoris.Example.Scribe/bin/Debug/net10.0
```

Start Daoris again and give a role the provider `scribe`. Node is found on your own search path. A role that needs another one
sets `PATH` in its `env`:

```json
"roles": { "outliner": { "cast": { "provider": "scribe" } } }
```

Ask that role to outline a file in its folder. The folder can hold any material. A repository is not needed.

## The program's protocol

One JSON object a line. Yours will differ. `Scribe.cs` is the only file that knows it.

| Daoris to the program | |
| --- | --- |
| `{"open":{"model":…,"may":["read","write"],"tools":[…]}}` | Once, first. What the role lets it do, and Daoris's tools with their input schemas. |
| `{"say":…,"before":…}` | A turn. `before` holds the work of the maker it takes over from, on the first turn only. |
| `{"answer":"1","ok":true,"text":…}` | The word on something it asked. Refused, `text` is the reason. |
| `{"stop":true}` | End the turn. The conversation goes on. |

| The program to Daoris | |
| --- | --- |
| `{"ready":true}` | It can take a turn. |
| `{"model":"scribe-1"}` | It took the turn, and this model runs it. |
| `{"text":…}` | Its words. |
| `{"ask":"1","does":"read","path":…}` | It wants to read or write a file and waits. |
| `{"did":"1","text":…}` | It did that, with what came of it. `"failed":true` where it went wrong. |
| `{"ask":"2","tool":"hand_back","with":{"result":…,"files":[…]}}` | It calls one of Daoris's tools and waits. |
| `{"end":"done"}` | The turn is over. Also `stopped`, or `failed` with a `why`. |

## What yours has to keep

- **Promise on the card only what the program does.** Scribe asks before each file, so its card says `Waits` for reading and
  writing and `Absent` for the rest. Leave out a class your program does not ask about. Daoris then keeps it from roles that need asking.
- **Report `Ran` from what the program said**, never from what was asked of it.
- **Answer everything it waits for**, a tool it made up or arguments that do not fit included. Otherwise the turn never ends.
- **Give `RunStart.Plain` with the first turn.** It is how work comes over from another maker's agent.
- **Hand results back through `RunDoor.Propose`.** It checks them and carries the files named with them.
- **End when the input ends.** `StreamRun` closes the input, Daoris gives the program two seconds, asks it to stop and then kills it and
  all it started.

Scribe leaves out signing in, token counts and limits, resuming a conversation, messages during a turn, pictures and the person's own
setup. `AccountAccess`, `Report`, `Card` and `SetupReader` are where each begins.
