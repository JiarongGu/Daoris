# 165. Tools over MCP, from either side

An agent of any maker hands its work back through a tool of Daoris. The same agent uses a reading list that some plugin brought. A program that
is no part of Daoris may want to offer a tool too, or use one. They all speak the Model Context Protocol. One package now speaks it for them,
as the server or as the caller. This serves goals 1, 4 and 9 in [the purpose](../purpose.md).

[Daoris.Driver.Protocol](../../src/Packages/Daoris.Driver.Protocol/McpServer.cs) references nothing and starts nothing. Whoever uses it brings
the streams and keeps the program behind them.

## Offer tools

```csharp
using Daoris.Driver;

var server = new McpServer("garden", "1", [new McpTool("water", "Waters a bed", schema)]);
await server.ServeAsync(to, from, async (tool, arguments, ct) => new McpResult(await WaterAsync(arguments, ct)), ct);
```

`to` is what the client reads and `from` what it writes. For a program that a client starts, they are its standard output and input.

- Tools run side by side. While one waits for a person, a ping is answered and the next call begins.
- A call the client gives up cancels its token and is not answered. The end of the client cancels every call.
- What the function throws is told to the model as the tool's failure, and so is a tool that does not exist.
- Calls begin in the order they came. The part before the first `await` holds up the next message, so put long work after it.
- A client is greeted in the version it asked for, from 2024-11-05 to 2025-11-25. One that asks for another gets the latest.

Some agents carry each message in an envelope of their own. Read it, answer it and write the envelope yourself:

```csharp
var asked = McpRequest.Read(message);
var answer = asked.Calls ? McpServer.Result(asked.Id, await CallAsync(asked)) : server.Answer(asked);   // none for a notice
```

`WireNames.Of` gives names that every maker's model accepts. `JsonRpc` writes the bare messages, which ACP shares.

## Use the tools of a program

```csharp
await using var client = new McpClient(to, from, "garden", "1") { Folder = "D:/garden" };
await client.OpenAsync(ct);                                        // client.Tools
var result = await client.CallAsync("water", arguments, ct);       // Text, Failed, Files
```

A tool that fails or is refused is a result with `Failed`. A server that refuses the greeting throws `McpRefused`, and one that stops
throws an `IOException` in every call it had, including a call still writing to a full pipe. Closing the connection cancels the writer.
Cancelling one call lets its line finish so that the next call gets a complete line of its own. A server may ask for the caller's `Folder`.

For a protocol of your own over lines, derive from `LinePeer`. It numbers the calls and keeps their lines apart.

## Try it

[Toolbox](../../examples/programs/Daoris.Example.Toolbox/README.md) is a program with this one package. It offers two tools to any agent
that speaks MCP and calls those of any program that does.

```sh
dotnet run --project examples/programs/Daoris.Example.Toolbox -- use node path/to/server.mjs
```

## Who does what

| Part | Owner |
| --- | --- |
| Lines, numbers, versions, listing, calling, giving up, words and files of a result | `Daoris.Driver.Protocol` |
| An agent's doors as tools, and what the runtime made of a call | `DoorServer` in `Daoris.Driver` |
| How an ACP program reaches them: a child, a pipe or a shell in WSL | `Daoris.Driver.Acp` |
| Claude Code's control requests, the tool's number in them, and its own way to write a picture | `Daoris.Driver.Claude` |
| Codex's own list of tools, which is no MCP | `Daoris.Driver.Codex` |
| A tool in a plugin's terms, and the name of a file it returned | `Daoris.Plugins.Connections` |
| Which program starts and ends, and which call is allowed | Hal, the plugin service and the runtime |

## What changed for an agent

ACP and Claude each had a server of their own, and plugins had the caller. The ACP one took a single call at a time. An agent that asked a
colleague could not even be told that the tools were there, and if its program gave up waiting, it could not hand back until the colleague had
answered. Both sides now share one, which takes calls as they come. An older client was told a version it might not know and could leave.
A result that holds a resource now reads as its words in the record of a Codex act too.

A new project for MCP was rejected. The driver protocol package already held the version, the names and the reading of results, had no
references, and is what drivers and plugin formats bring with them.

## What it does not do

- Only tools, over streams. There are no prompts, no resources of a server's own, no HTTP, and no notice of a changed list.
- An act whose call was given up stays open in the conversation until it is answered or the turn ends. Nobody receives the answer.
- The checks used stand-ins, recorded lines and a Node server. No maker's account was used.
