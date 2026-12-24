# 142. A document for an agent and a driver for another program

A person shares a spreadsheet. The agent may have no spreadsheet application. A writer of a new driver
may have no checkout of Daoris. Both should be able to use what they receive. [The inventory](141-package-boundaries.md)
records the trials. [The package guide](140-packages.md) has the build commands.

## One original, more than one use

The [document package](../../src/Packages/Daoris.Documents/README.md) builds one model of the material.
The preview can choose its language. Text for an agent uses stable headings across display languages.
A formula without a saved value stays a formula. Hidden sheets stay out of the text. Pictures, chart data
and layout can be lost in extraction, so the original remains authoritative.

The [page](../../src/Daoris.Page/src/core/materials.ts) keeps the original first. It sends readable
text through the same upload operation when there is some, including reported gaps. A failed read or
second upload leaves the original available. The message still carries one attachment. Taking it back
and sending it again preserves both paths. A driver receives paths in the working folder. The text is
available to read without injecting a whole book into the conversation.

[Placement](../../src/Daoris.Runtime/Placing.cs) accounts for each stored path once per running agent,
including pictures and text. Deduplicating by the original first would lose a rendition offered later.
Repeated mentions of one stored file under the same name keep the available renditions on one attachment.
On a fresh start the runtime can put all the copies back from the same record.

## A driver from one package reference

A driver registers with `IExtension<T>`. It uses `Daoris.Driver` to talk to a program, `Daoris.Runtime.Protocol`
to receive a turn and report what happened, and `Daoris.Hal.Calls` to use the handles it was given.
The extension interface itself lives in `Daoris.Extension`. [Daoris.Driver.Protocol](143-drivers-and-formats.md)
supplies the shared tool vocabulary. Kernel services moved to
`Daoris.Extension.Services` so a driver writer can restore these packages without the kernel,
the session implementation or a database. The bus still judges requests. The platform owns processes.

[An example](../../examples/extensions/Daoris.Example.Scribe/) runs a local program with its own protocol.
It can use either the projects here or one direct package reference. Its tests supply a Windows platform.
Provider integration tests may use the runtime to exercise the assembled system. The references report
accounts for these test dependencies separately from the production driver.

Native drivers and service extensions built against the earlier assemblies need to be rebuilt and
installed again. Some types changed assemblies while keeping their namespaces. The loader can report
missing types or members. It does not negotiate contract versions. An ACP description stays a text file.

## One entry for each installed host

An ACP program can start a child to speak to the tools its session offers. A library on its own lost
the runtime configuration needed to start that child. The [driver](../../src/Daoris.Driver.Acp/AcpTools.cs)
now asks the program to run the same host again with the pipe name. The desktop and console recognise
that invocation before normal startup. The child relays bytes and exits when either side closes.
The program on a WSL site keeps using that site's transport.

The checks used a spreadsheet written by an external library, a driver compiled from a local package feed,
and local stand-ins for provider programs. Both installed entry points relayed a request and a reply with
an empty search path. The independent ACP consumer also ran from a self-contained single file.
Scribe installed in the new host, read two sheet names through the extracted file and returned an outline.
Another run opened a home containing an earlier Echo. The settings view identified the failed driver,
the host stayed available and the extension could be removed. These checks used no provider accounts.
