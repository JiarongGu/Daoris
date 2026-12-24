# Toolbox: tools over MCP without Daoris

An ordinary program with one Daoris package, `Daoris.Driver.Protocol`. It has both sides of MCP. No agent, host or account is needed to try it.
Copy the folder and put your tools in place of its two.

| Start | What it does |
| --- | --- |
| `serve` | Offers `budget` and `remind` to whoever started it |
| `use <program> [arguments ...]` | Starts any MCP program and lists its tools |
| `use <program> [arguments ...] --call <tool> <json>` | Calls one of them. The exit code is 1 where it failed |

## Run it

In this repository, from its root:

```sh
dotnet build examples/programs/Daoris.Example.Toolbox
```

Anywhere else take the package from a feed ([how to make one](../../../docs/rebuild/140-packages.md)):

```sh
dotnet build Daoris.Example.Toolbox -p:DaorisVersion=<version> -p:RestoreAdditionalProjectSources=<folder of the packages>
```

Then let it use itself, by the whole path of the program that was built, or any other server:

```sh
toolbox use D:/tools/Daoris.Example.Toolbox.exe serve --call budget '{"items":{"Train":240,"Hotel":135.5}}'
toolbox use node D:/plugins/server.mjs
```

The first prints the costs, their sum and the kind and size of the picture it was sent.

## Give it to an agent

Any agent that starts MCP programs takes `D:/tools/Daoris.Example.Toolbox.exe` with the argument `serve`. For Daoris put it in a folder with this
`plugin.json` and add the folder in Settings:

```json
{ "name": "toolbox", "mcpServers": { "toolbox": { "command": "D:/tools/Daoris.Example.Toolbox.exe", "args": ["serve"] } } }
```

`Program.cs` starts and ends the other program itself. The package only speaks. [Note 165](../../../docs/rebuild/165-mcp-tools.md) has the calls.
