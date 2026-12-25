# Adding to Daoris

This page is for whoever writes a plugin. A program that [hosts agents itself](#a-host-of-your-own) and the two
[example repositories](#the-example-repositories) are at its end.
To offer tools from a .NET program of your own, or to use another's without Daoris, start with [Toolbox](programs/Daoris.Example.Toolbox/README.md).
To share one computer among many agents or checks in a host of your own, start with [Machine](programs/Daoris.Example.Machine/Program.cs)
([note 176](../docs/rebuild/176-sharing-a-machine.md)).

There are two ways in. Both start with a folder and *Settings → Extensions → Add from a folder*. An agent you already have
that speaks ACP needs neither code nor a build: [describe it](#a-program-that-speaks-acp).

The commands below are written for `daoris-host`, the console program. The Windows archive brings it as `daoris-host.exe` beside
`Daoris.exe`: run it from that folder as `.\daoris-host.exe`. In a source checkout write
`dotnet run --project src/Daoris.Drivers --` in its place, as in `dotnet run --project src/Daoris.Drivers -- extension list`.

| | A plugin | A native plugin |
|---|---|---|
| Brings | tools and skills for agents | a model driver, the system layer (HAL), a service on the bus, a window panel, a plugin format, or several at once |
| Written in | any language that can speak MCP on its standard streams, or only Markdown | .NET 10 |
| Runs | as a program of its own, beside the session that uses it | inside Daoris, with everything Daoris may do |
| Takes effect | at once | from the next start |
| Example | [reading-list](plugins/reading-list) | [Echo](extensions/Daoris.Example.Echo/Echo.cs) (driver), [Scribe](extensions/Daoris.Example.Scribe/README.md) (external program), [Headroom](extensions/Daoris.Example.Headroom/Headroom.cs) (HAL), [Journal](extensions/Daoris.Example.Journal/Journal.cs) (service and panel), [Daybook](extensions/Daoris.Example.Daybook/Daybook.cs) (background service) |

## A plugin

[reading-list](plugins/reading-list) needs nothing but Node:

```text
reading-list/
  plugin.json                    its name, and the program behind its tools
  server.mjs                     that program: MCP, one JSON object a line
  skills/weekly-pick/SKILL.md    instructions an agent asks for by name
```

1. Copy the folder anywhere, give `plugin.json` a `name` of its own (letters, digits, `-` and `_`) and change the tools.
2. Choose the folder in Settings. Daoris shows what it holds and what it would start. Nothing has run yet.
3. Press *Install*. The program starts once to list its tools. If it cannot, Settings says why, with its last lines.
4. Ask an agent for something the tool does. Each tool has a permission like any other action. One marked
   `destructiveHint` asks the person first.
5. After changing the files, press *Read again*. Until then agents are offered what was installed.
6. *Remove plugin* stops its programs and deletes the folder Daoris kept for it. Yours stays.

The program finds its own folder as `${PLUGIN_ROOT}` in `plugin.json` and its data folder in the variable `PLUGIN_DATA`.
Write logs to standard error: standard output is the protocol. A plugin made for another agent, with its
`plugin.json` in a hidden folder and its servers in `.mcp.json`, is read as it is
([what is read](../docs/rebuild/49-layer-5.md#install-a-plugin)).

From a terminal, `daoris-host serve --seat console` takes the same steps. Write the path with forward slashes:

```text
press plugins look folder=D:/plugins/reading-list
press plugins install folder=D:/plugins/reading-list id=reading-list
```

## A native plugin

An ordinary class library. A public class with a public constructor without parameters implements
[`IExtension<T>`](../src/Daoris.Extension/Extension.cs) for each contract it extends. A plugin can extend several.

| `T` | Extends |
|---|---|
| `IPlatform` | the system layer: files, programs, load |
| `IReadOnlyList<IDriver>` | model providers |
| `IReadOnlyList<IPluginDriver>` | plugin formats |
| `IReadOnlyList<IService>` | services on the kernel's bus. They follow, take, schedule and intercept ([note 100](../docs/rebuild/100-plugin-services.md)) |
| `IReadOnlyList<DisplaySource>` | window panels ([note 88](../docs/rebuild/88-plugin-displays.md)) |

For a program that speaks ACP, start with an [ACP description](../docs/rebuild/120-acp-programs.md).
For a driver with its own line protocol, use [StreamRun](../src/Daoris.Driver/StreamRun.cs) for the
process, streams and shutdown. The driver interprets the program's messages.

### Build it outside this repository

A driver can use [the packages](../docs/rebuild/140-packages.md) alone. Copy
[Scribe](extensions/Daoris.Example.Scribe/) to a new folder, add the package feed as a NuGet source
and set `DaorisVersion` to the version used by the host. Run
`dotnet test Daoris.Example.Scribe/tests -p:DaorisVersion=<version>` to run a local program through
the driver. The driver uses `Daoris.Driver`. Its tests also use the Windows platform.

For a plugin format, copy [Paper](extensions/Daoris.Example.Paper/README.md) and build it from the same feed.
It includes a sample folder and a tool. The host supplies the program streams when the session uses that tool.

An extension can also stand on one that is already packaged. Reference `Daoris.Plugins.Packages`, or a model driver such as
`Daoris.Driver.Claude`, and use its public types from your own class. That library is an extension too, and lies in your output folder.
Daoris installs yours and makes only its parts: whatever another assembly in the folder uses, or was built with, belongs to that one.

- Set `CopyLocalLockFileAssemblies` to `true`, as Paper does, so the folder carries the packages at the version you built with.
- Keep the `.deps.json` the build writes. It alone names a package that none of your types uses.
- Give a driver or format a name of its own. A driver with a provider's present name takes that driver's place, and a second format
  of one name is left out.
- Install two extensions that do not use each other from two folders. One folder with both is refused, and both are named.

Echo, Headroom, Journal and Daybook use the same references in the checkout and in a package feed.
The [Daybook walkthrough](extensions/Daoris.Example.Daybook/README.md) also runs the service against a local kernel.
Copy [Extension.props](extensions/Extension.props) and your example folder side by side.
Use a package source that holds the [Daoris packages](../docs/rebuild/140-packages.md) and set
`DaorisVersion` to the version built for your host. For example, from the folder holding the copy run

```powershell
dotnet build Daoris.Example.Journal -p:DaorisVersion=0.1.0-local.1
```

To use an installed host's assemblies directly, set `DaorisFolder` to the directory holding
`Daoris.Extension.dll` and leave `DaorisVersion` unset. Both properties can be environment variables.
In a source checkout leave both unset.

Install the build output directory, such as `Daoris.Example.Journal/bin/Debug/net10.0`.
Rebuild and reinstall existing native extensions after a contract moves between assemblies.
A plugin the host can no longer load is named in Settings with the reason.

### Install, change, remove

Choose the output folder in Settings and confirm that it is a system extension, or with Daoris closed or open:

```text
daoris-host extension install D:\work\Daoris.Example.Echo\bin\Debug\net10.0
daoris-host extension list
daoris-host extension disable Daoris.Example.Echo
daoris-host extension enable Daoris.Example.Echo
daoris-host extension remove Daoris.Example.Echo
```

Daoris copies the folder into its home, so building again changes nothing until you install again. Every change takes part
from the next start. Until then Settings lists what runs now and what the next start takes.

To try Echo, start Daoris again and give a role the provider `echo`. It hands every brief straight back.

### A program that speaks ACP

Many agents can be started by an editor over the [Agent Client Protocol](https://agentclientprotocol.com). Such a program becomes a
provider beside the others with a folder that holds one file, `acp.json`. [opencode](extensions/opencode/acp.json) is one for
[OpenCode](https://opencode.ai/docs). It follows OpenCode's documentation of December 2026 and has not been run against the program yet.

1. Install the program and sign in the way its maker says, for OpenCode `opencode auth login` in a terminal.
2. The example names two OpenCode agents that decide what it asks about. Add them to `~/.config/opencode/opencode.jsonc`:

   ```jsonc
   {
     "agents": {
       // For a role that does not allow everything: each of these acts waits for Daoris.
       "careful": {
         "mode": "primary",
         "permissions": [
           { "action": "edit", "resource": "*", "effect": "ask" },
           { "action": "shell", "resource": "*", "effect": "ask" },
           { "action": "webfetch", "resource": "*", "effect": "ask" },
           { "action": "websearch", "resource": "*", "effect": "ask" },
           // A subagent has permissions of its own, and code would call several tools as one.
           { "action": "subagent", "resource": "*", "effect": "deny" },
           { "action": "execute", "resource": "*", "effect": "deny" }
         ]
       },
       // For reviews: it reads, and hands back through Daoris.
       "reviewer": {
         "mode": "primary",
         "permissions": [
           { "action": "*", "resource": "*", "effect": "deny" },
           { "action": "read", "resource": "*", "effect": "allow" },
           { "action": "glob", "resource": "*", "effect": "allow" },
           { "action": "grep", "resource": "*", "effect": "allow" },
           { "action": "webfetch", "resource": "*", "effect": "allow" },
           { "action": "daoris_*", "resource": "*", "effect": "allow" }
         ]
       }
     }
   }
   ```

3. Add the folder in Settings, or run `daoris-host extension install D:/Daoris/examples/extensions/opencode`, and start Daoris again.
4. Under *Accounts* add an account for `opencode` and check it. It lists the models OpenCode offers and, with `eachModel`, the efforts
   each of them has. Nothing is sent to a model.
5. Give a role the provider `opencode` and one of those models. It works, asks, hands over and hands back like the rest of the team.

[claude-acp](extensions/claude-acp/acp.json) is the same for Claude Code through its
[ACP adapter](https://github.com/agentclientprotocol/claude-agent-acp), and needs no settings of the person's own:

1. Install the adapter with `npm install -g @agentclientprotocol/claude-agent-acp`. It brings its own Claude Code. To use another one, set
   `CLAUDE_CODE_EXECUTABLE` under `environment`.
2. Add the folder and start Daoris again. Under *Accounts* add an account for `claude-acp`, sign in and check it.
3. Give a role the provider `claude-acp`. One that names no model gets the account's recommended one, and each turn shows which model that was.

If the adapter is not on the search path, write it as `"command": ["node", "D:/tools/claude-agent-acp/dist/index.js"]` and begin `signIn` with the same two.
Its limits are in [note 196](../docs/rebuild/196-acp-desktop.md).

For another program change `name` and `command`. Those two are enough for roles that allow everything. Leave out `asks` and `readOnly`
unless the program really has such a way to start: Daoris ends a session that does what its description says it would ask about.
[Note 120](../docs/rebuild/120-acp-programs.md) lists every field.

### When it goes wrong

- A plugin that throws, or takes more than 30 seconds to load or to take a turn, is left out and named with the reason.
- One that extends the system layer ends the start instead, because everything stands on it. The message gives the command
  that removes it. That command loads no plugin.
- A panel that throws or does not return keeps what it last showed and says so. The window goes on.
- A service that falls is opened again ([note 100](../docs/rebuild/100-plugin-services.md#when-a-service-falls)).

## A host of your own

[Context](Daoris.Example.Context/Program.cs) is a console program that keeps a conversation itself. It says what two agents of
different makers have before them, and makes room when the second one's window is too small
([note 163](../docs/rebuild/163-context-package.md)). Outside this repository build it with
`-p:DaorisVersion=<version>` from a feed that has `Daoris.Runtime.Context`.

## The example repositories

Two miniature projects, [`engine/`](engine/README.md) and [`game/`](game/README.md), each a declaration and an authored
brief. They are test inputs: `tests/Daoris.Doctrine.Tests` copies each into a scratch repository, runs `daoris apply`, and
requires `daoris check` (managed parts, links, budget) to pass. No stock output is kept beside them. The engine also
declares that it provides a chunk format, and the game that it uses it. Neither has code, and Daoris
[shows the one under the other](../docs/rebuild/164-project-dependencies.md) once both are registered.

### How a repository joins

With the .NET 10 SDK, install the command from a [local build](../docs/rebuild/140-packages.md).
From the Daoris source root, run `dotnet tool install Daoris.Doctrine --source _fixtures/packages --tool-path _fixtures/bin`.
For a prerelease build add `--version` with its exact version. Put the resulting directory on the current
shell's PATH or use the absolute path to its `daoris` executable. Run the steps below in the target repository.

1. Write `daoris.json` (its paths, the brief's budget, its own entries folder) and the brief, with
   the markers `<!-- daoris:begin -->` and `<!-- daoris:end -->` where the block goes, or none: apply appends them.
2. Run `daoris apply`: the block, the entries under `.claude/skills/` and `daoris.lock` are written. Commit them.
3. Put `daoris check` in the repository's checks.
