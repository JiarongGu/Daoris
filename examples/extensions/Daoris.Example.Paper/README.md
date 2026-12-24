# Paper: a plugin format of its own

This is a complete plugin format, with a folder layout and a tool protocol that Daoris does not know. Copy the folder and put yours in its
place. A plugin with a `plugin.json` and MCP tools needs [no code](../../README.md#a-plugin).

| File | What it is |
| --- | --- |
| `Paper.cs` | The format: how a folder is read, how its skills and programs start, and the lines the programs speak. |
| `sample/` | A plugin in this format, with one skill and one tool. |

It uses `Daoris.Plugins.Connections`, which brings `Daoris.Plugins.Protocol`, `Daoris.Driver.Protocol`, `Daoris.Hal.Calls` and
`Daoris.Extension`. The host, kernel and model runtime stay outside this package. Daoris installs the plugins, asks the person where a tool needs
it, and starts and ends the programs.

## Use it in Daoris

```sh
dotnet build Daoris.Example.Paper -p:DaorisVersion=<version> -p:RestoreAdditionalProjectSources=<folder of the packages>
daoris-host extension install Daoris.Example.Paper/bin/Debug/net10.0
```

In this repository leave out both properties. Use the version your Daoris was built from
([how to make the packages](../../../docs/rebuild/140-packages.md)). Start Daoris again and choose `sample` in Settings as any plugin's folder.
Its tool needs Node on the `PATH`.

## The programs' protocol

One JSON object a line. Yours will differ. `PaperConnection` is the only class that knows it.

| Daoris to the program | The program to Daoris |
| --- | --- |
| `{"id":1,"list":true}` | `{"id":1,"tools":[{"name":…,"description":…,"input":{…},"destructive":true}]}` |
| `{"id":2,"tool":"total","arguments":{…}}` | `{"id":2,"text":…}`, with `"failed":true` or a `"file"` to keep |
| `{"id":2,"cancelled":true}` | nothing |

## What yours has to keep

- **Reading runs nothing.** `ReadAsync` looks at files through the lease it is given. A folder of another format gives an empty list.
- **Start nothing yourself.** `StartAsync` says what to start. Daoris starts it, with the permissions and limits of the session.
- **Name the plugin's own files whole.** A program works in the session's folder, not in the plugin's.
- **Answer several calls at once, and throw an `IOException` once the program is gone.** `LineConnection` does both. A connection written
  without it has to.
- **A tool that could not do its work is a result with `Failed`.** An exception means that nobody knows what became of it.
