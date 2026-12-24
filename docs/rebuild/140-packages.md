# 140. Core and independent packages

See [the project inventory](141-package-boundaries.md) for the boundary of each package and the trials behind it.

A person can work with agents without having Git or WSL installed. A change to the way a repository is read,
a distribution is opened or a command is parsed should be possible to develop and check on its own.

## Project map

| Folder | Owns | Dependencies in this tree |
| --- | --- | --- |
| `src/Core/Daoris.Kernel` | Messages, permissions, scheduling and facts | SQLite |
| `src/Daoris.Hal.Protocol` | Machine requests on the bus | Kernel, Hal.Calls |
| `src/Daoris.Hal.Service` | Attach a platform to an embedded kernel | Kernel, HAL, Hal.Protocol |
| `src/Daoris.Extension.Services` | Install a native service on the bus | Kernel, Extension |
| `src/Packages/Daoris.Accounts` | [Provider accounts](145-accounts.md): their environment, sign-in, checks, usage readings and what the turns used | Runtime.Protocol |
| `src/Packages/Daoris.Admission.Scheduling` | [Sharing one machine](176-sharing-a-machine.md): what starts now, what waits and why, and what the same work cost before | Hal.Calls |
| `src/Packages/Daoris.Configuration.Protocol` | Project and room names, registered repositories, scopes and cast obstacles | Runtime.Protocol |
| `src/Packages/Daoris.Runtime.Context` | [What an agent has before it](163-context-package.md): where each part came from, how full it is, how room is made and what the next agent gets | Runtime.Protocol |
| `src/Packages/Daoris.Runtime.Facts` | Read and write session events and follow [lesson history](157-lesson-history.md) | Kernel, Configuration.Protocol, Runtime.Protocol, Runtime.Context |
| `src/Packages/Daoris.Delivery.Facts` | What the record says of a check, a reading and a landing | Runtime.Protocol |
| `src/Packages/Daoris.Work.Facts` | [The shared work](161-work-facts.md) across conversations and projects: who has it, what is out and what came back | Kernel, Configuration.Protocol, Runtime.Protocol, Runtime.Context, Runtime.Facts, Delivery.Facts |
| `src/Packages/Daoris.Map.Analysis` | [What projects provide and use](164-project-dependencies.md), read from any files, and whom a change reaches | None |
| `src/Packages/Daoris.Map.Facts` | The same for the registered repositories, from the record | Kernel, Configuration.Protocol, Map.Analysis |
| `src/Packages/Daoris.Views.Display` | Describe a panel that follows events | Kernel |
| `src/Core/Daoris.Hal` | Machine contracts shared with platform implementations | None |
| `src/Packages/Daoris.Hal.Git` | Repositories and objects through LibGit2Sharp | HAL contracts |
| `src/Packages/Daoris.Passages` | [Part of a long text or file](177-going-back-to-the-original.md) by line, place or words, and Git's name for a content | Hal.Calls |
| `src/Packages/Daoris.Repositories` | [Asking and changing repositories](146-repositories.md) as a service, by the library or a Git that Hal starts | Kernel, Hal.Protocol |
| `src/Packages/Daoris.Hal.Wsl` | Distribution discovery, mounts, processes, watches and [deletes](154-wsl-files.md) | HAL contracts |
| `src/Packages/Daoris.Hal.Windows.Processes` | [Programs that end with whoever started them](148-ending-programs.md), on Windows | HAL contracts |
| `src/Packages/Daoris.Commands` | Command words, argument display and explicit script invocation | None |
| `src/Daoris.UI` | React components and their styles, as the npm package `@daoris/ui` | Documents |
| `src/Daoris.Hal.Windows` | Windows platform and filesystem | HAL contracts, Hal.Windows.Processes, Git, WSL |
| `src/Daoris.Doctrine` | Offline repository tool `daoris` | Embedded canon |
| `src/Packages/Daoris.Documents` | Read, compare and write documents in Node and browsers | None |
| `src/Daoris.Hal.Calls` | Calls, streams, leases, paths and load readings seen by a caller | None |
| `src/Daoris.Runtime.Protocol` | Driver contracts, run inputs, results and event names | Hal.Calls |
| `src/Daoris.Extension` | Register an extension | None |
| `src/Packages/Daoris.Driver.Protocol` | [Tools over MCP](165-mcp-tools.md) as a server or a caller, JSON fields and tool names | None |
| `src/Daoris.Driver` | Stream lifetime and an agent's doors as tools | Driver.Protocol, Runtime.Protocol, Extension |
| `src/Daoris.Driver.Acp` | ACP sessions, dialects, tools and account checks | Driver |
| `src/Daoris.Driver.Claude`, `src/Daoris.Driver.Codex`, `src/Daoris.Driver.Grok` | One maker per adapter | Driver or Driver.Acp |
| `src/Daoris.Plugins.Protocol` | Plugin formats, skills, connectors and tool contracts | Hal.Calls, Extension |
| `src/Daoris.Plugins.Connections` | A plugin's tools over MCP or a line protocol, on supplied streams | Plugins.Protocol, Driver.Protocol |
| `src/Daoris.Plugins.Packages` | The built-in plugin.json format | Plugins.Connections, Commands |

`tests/Core` and `tests/Packages` mirror these folders. The solution groups the projects that compose them
by responsibility. Core also shows the HAL protocol and service. Platform supplies the Windows implementations.
Services decide what work to do, Drivers connect agents, Desktop assembles the host and its views, and Tools
contains development commands. These solution groups leave the projects at their existing paths in the tree.

## Work on one package

Run the corresponding line from the repository root with the .NET 10 SDK. These suites need no live agent,
Windows desktop, Git executable or running distribution.

```sh
dotnet test tests/Packages/Daoris.Hal.Git.Tests
dotnet test tests/Packages/Daoris.Repositories.Tests
dotnet test tests/Packages/Daoris.Passages.Tests
dotnet test tests/Packages/Daoris.Hal.Wsl.Tests
dotnet test tests/Packages/Daoris.Commands.Tests
dotnet test tests/Packages/Daoris.Accounts.Tests
dotnet test tests/Packages/Daoris.Admission.Scheduling.Tests
dotnet test tests/Packages/Daoris.Work.Facts.Tests
dotnet test tests/Packages/Daoris.Map.Analysis.Tests
dotnet test tests/Packages/Daoris.Runtime.Context.Tests
dotnet test tests/Packages/Daoris.Driver.Protocol.Tests
dotnet test tests/Daoris.Driver.Tests
dotnet test tests/Daoris.Plugins.Connections.Tests
```

For a comparison against the installed Git on Windows run `dotnet test tests/Packages/Daoris.Hal.Git.Windows.Tests`.
`dotnet test tests/Packages/Daoris.Hal.Windows.Processes.Tests` starts and ends programs of its own there.
For real host and distribution tests see [WSL](139-wsl.md). Keep cases that need those systems in their integration suites.

## Consume a build

Use Node 26 and the .NET 10 SDK to create a local feed. Choose a fresh version on each build so an
existing cache cannot mask the change. The command packs the projects that import `src/Package.props`
in one invocation. Add one or more package names after the output folder to build just those packages
and their dependencies in this tree. It checks the whole selection before starting the SDK. Use a new
folder to see the exact contents of a smaller feed. Keep your regular NuGet sources
for LibGit2Sharp when consuming Git or Windows, Microsoft.Data.Sqlite when embedding the kernel and YamlDotNet for the map.

```sh
node tools/packages.ts 0.1.0-local.1 _fixtures/packages
node tools/packages.ts 0.1.0-local.2 _fixtures/platform Daoris.Hal.Git Daoris.Hal.Wsl
```

Each package carries its guide as the README from that build. Packing prints repository paths as text beside their labels.
Use the matching checkout to follow them. External links stay live. The packages are not published anywhere yet.

Reference `Daoris.Hal.Windows` alone for a complete Windows implementation. Create a `WindowsPlatform`
and return the exit code if `platform.Enter(args)` supplies one, before parsing the application's own
arguments. This lets the same executable deliver a graceful stop. Use `platform.Processes.OpenGroup()`
for programs with a shared lifetime. Dispose the group and each tree and read or drain both output streams.
The platform supplies the existing process owner and drive mappings to WSL. Hosts that already have
their own implementation can consume the individual packages.

Install `Daoris.Doctrine` as a .NET tool from this feed. It carries the help entries and needs no desktop.
See [the examples](../../examples/README.md#how-a-repository-joins) for its first run.

The platform gives `GitRepositories` its path adapter. Opening the first repository loads libgit2 and
configures its process-wide search paths, ownership handling and recognized extensions. Other callers sharing this
native library in the same process see those settings too. Neither user nor repository configuration is edited.
Daoris.Repositories obtains the repository through the existing HAL lease. A Git it starts handles checkout operations
and operations the library cannot perform faithfully. Examples include replaced history, checkout-specific
settings, a change of file kind and a file in the way of a tree entry. Writers to the same object database
share a lock, including across linked checkouts. Reads remain concurrent. All program starts still
go through the platform's process owner. A denied lease stays denied.

`WslSites` accepts the platform's existing program starter. The caller supplies the registered distributions,
mapped drives and clock. `WslProcesses` puts the sites over that starter, so one owner starts and ends programs
on both sides. `CommandLine.Program` reads a program and its arguments. Pass a script to
`CommandLine.Script` to preserve the text for the selected system's shell. An existing argument array needs
neither parser. The package starts no process.

## Drivers and extensions

Install just the adapter you need or supply [a new plugin format](143-drivers-and-formats.md).
The [Paper example](../../examples/extensions/Daoris.Example.Paper/) builds outside this tree.

For your own line protocol reference `Daoris.Driver`. The [Scribe example](../../examples/extensions/Daoris.Example.Scribe/)
builds against either the local projects or a package feed. Its driver does not require the kernel, the host
or SQLite. An extension that supplies a platform only needs `Daoris.Extension` and `Daoris.Hal`.
A service receives the kernel handle through `Daoris.Extension.Services`. Add `Daoris.Hal.Protocol`
for machine requests. Add `Daoris.Runtime.Facts` to read session events, `Daoris.Work.Facts` to follow tasks,
`Daoris.Map.Facts` to follow dependencies or `Daoris.Views.Display` to contribute a panel. [Journal and Daybook](144-extension-consumers.md) show these capabilities.
Build an extension using the package version of the installed host, then install
its output folder. [Building examples](../../examples/README.md) also covers building against the host files.

A host using `Daoris.Driver.Acp` should call `AcpTools.Enter(args)` at process entry. Return its exit code
if present, before creating any window. An ACP program can then start the installed executable to reach
its session's tools. The Daoris desktop and console use the same `Installed.Enter` for platform and ACP
helpers. An ACP program running in WSL uses the site's own transport.

## Documents

The page consumes [the document package](../../src/Packages/Daoris.Documents/README.md) as a local dependency.
After the first checkout or a change of its dependency declaration run `npm ci --prefix src/Daoris.Page`.
The package's source tests use Node 26 alone. The last four commands prepare and check the distributable.

```sh
node --test src/Packages/Daoris.Documents/src
npm ci --prefix src/Packages/Daoris.Documents
npm run build --prefix src/Packages/Daoris.Documents
npm run test:package --prefix src/Packages/Daoris.Documents
npm pack ./src/Packages/Daoris.Documents/dist --pack-destination _fixtures/packages
```

## The components

`@daoris/ui` is described in [99](99-independent-ui.md). Build Documents above first. Its compiled
files travel in the UI archive. The consumer supplies React and React DOM.

```sh
npm ci --prefix src/Daoris.UI
npm run build --prefix src/Daoris.UI
npm run test:package --prefix src/Daoris.UI
mkdir -p _fixtures/packages
npm pack ./src/Daoris.UI/dist --pack-destination _fixtures/packages
```

The declarations name the built files, so a project that resolves modules as Node does reads the same types as one with a
bundler. In the package `@daoris/ui/style.css` holds the sheets of every group. The desktop page builds from the library's
source, where the same name gives the shared values alone and each component brings its own sheet.
