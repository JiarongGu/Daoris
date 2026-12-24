# 143. Using a driver or bringing a plugin format

An agent may need the same tools in a conversation, a room or another project. A person can bring
a folder of skills, a program of their own or an extension to the system. None of these choices
should require the author to import Daoris scheduling. [Build the packages](140-packages.md).

## What goes into the feed

The solution already records the projects, and each independent project imports `src/Package.props`.
The pack command and the check runner share one traversal of project references, including imports.
Start at the requested packages or, by default, all packable projects. The command collects shared
dependencies once, checks that every project reached will have a package, makes one solution filter
and gives them all the same version. The installed drivers come from the composition project, including
its imported props. The test checks that each of those drivers can be packaged. There is no second
list to remember when wiring a new one.

## Two consumers of the same protocol

A driver offers Daoris tools to an agent. A plugin connection calls tools in a program the session
has been given. Both need JSON fields and the MCP version. Taking these from the model driver library
used to bring the runtime contracts into every plugin. Both sides of the talk now live in
`Daoris.Driver.Protocol`, with no project references ([165](165-mcp-tools.md)). `DoorServer` in `Daoris.Driver`
gives it the running agent's doors and outcomes. `McpConnection` in `Daoris.Plugins.Connections` gives a
plugin's caller the tools of the program on the other side.

The host still starts and stops the program through the platform. The plugin service keeps installation,
permissions, the working folder and file delivery. A format describes how to read a folder, render a skill,
prepare a start and speak to the connector. A plugin can still join other services, intercept messages,
provide a driver or replace a platform through the [extension points](../../examples/README.md).

## Use one side

- Pick `Daoris.Driver.Claude`, `Daoris.Driver.Codex` or `Daoris.Driver.Grok`. Supply the adapter to
  `IExtension<IReadOnlyList<IDriver>>` and call `Extend` with the current drivers and host start.
  Registration and description need no account. A turn needs the maker's program and its own account.
  For an ACP host, handle `AcpTools.Enter(args)` before starting the application.
- To read an ordinary `plugin.json` folder, use `Daoris.Plugins.Packages`. For another layout use
  `Daoris.Plugins.Protocol` alone or use `Daoris.Plugins.Connections` for MCP and other line protocols.
  [Paper](../../examples/extensions/Daoris.Example.Paper/) supplies a working format and a tool.
  A caller can cancel its own request while the connection continues to answer the others.

An extension can build on another packaged implementation. The loader follows assembly references
and the build's `.deps.json` through intermediate libraries. A dependency that exports extension classes
therefore stays a dependency, even when an author inherits one of those classes. Two independent entries
in a single folder still need separate installs. Simply copying an unrelated DLL beside an extension
does not declare a dependency.

Rebuild and reinstall native formats and drivers against this set of assemblies. Folder descriptions
and skills keep their current format. The program that uses a plugin owns the decision to install it.

## One reading of the agent's words

An agent may send Markdown into chat or hand it back as a file. The old renderers disagreed about
numbered lists, notes and footnotes. `@daoris/documents` owns the meaning of a passage, including
the distinction between a footnote and an ordinary link. The UI's article components supply its
rendering. Each surface can still give code, files, tables and links their own actions. An agent reading
the document in Node needs no React or browser.

The desktop builds from source. The UI archive carries its own compiled reader so it can be installed
away from the checkout. When setting up a worktree, check the destination of local package links.
An npm lock can survive the loss of a link, and the link entry itself has no package version.

## Finding a setting

The preferences shell fits its page names into rows in narrow windows. Choice groups wrap with their
labels so the first choices stay in view. The permissions page shows overridden choices first within
each source, keeping the reason beside the choice. The kernel still decides which rule applies.
