# 141. What can travel on its own

A writer may bring a brief and a spreadsheet. A developer may bring a repository on another drive.
Both can hand the work to another agent and get the result back. Keep that choice in Daoris. A package
earns its own build when a caller can use its work without starting a session or importing product policy.
[Build and consume the packages](140-packages.md). [Follow one checkout across systems](139-wsl.md).

## The project inventory

The solution groups production projects, tests and extension examples by the responsibility they serve.
The page, components and document readers are separate Node projects. The names below omit the Daoris prefix.

| Responsibility | Projects | Boundary |
| --- | --- | --- |
| Core | Kernel, Hal | Kernel owns messages, permissions, scheduling and facts. The HAL contracts can travel alone. |
| Machine | Hal.Git, Hal.Wsl, Hal.Windows.Processes, Commands, Hal.Windows | The first four can be developed individually. The Windows implementation composes the first three with file access. A host that only starts programs takes [Hal.Windows.Processes](148-ending-programs.md) alone. |
| Events and panels | Configuration.Protocol, Runtime.Facts, Views.Display | An extension follows typed session events and [lesson revisions](157-lesson-history.md), identifies the project and room and contributes a panel independently of the desktop. |
| Shared work | Delivery.Facts, Work.Facts | A host, a plugin or a view reads [who has what and what came back](161-work-facts.md) from the record. Starting, checking and landing stay with Work and Delivery. |
| What projects need | Map.Analysis, Map.Facts | A tool or a plugin [reads any files, matches them and asks whom a change reaches](164-project-dependencies.md). Following main lines, the doors and what is recorded stay with Map. |
| An agent's context | Runtime.Context | A host explains [where a context came from, what was counted and what fits](163-context-package.md) with a driver alone. Which agent comes next and what a session has open stay with Runtime. |
| Sharing the machine | Admission.Scheduling | A host asks [what may start now and why something waits](176-sharing-a-machine.md), hands over readings and starts the work itself. Asks over the bus, the reading through Hal and the file of costs stay with Admission. |
| Long outputs and files | Passages | A host opens [one line or a few](177-going-back-to-the-original.md) of a text on its own lease or in memory. Which text somebody may open stays with Runtime and Copies. |
| Repositories on the bus | Repositories | A service reads commits, compares checkouts and changes a repository. [Which copy is held, saved or deleted](146-repositories.md) stays in Copies. |
| HAL on the bus | Hal.Calls, Hal.Protocol, Hal.Service | Callers receive leases. The service checks permissions using the kernel. |
| Product services | Admission, Configuration, Copies, Delivery, Map, Records, Work, Work.Service | Keep decisions about places, people, reservations, delivery and recovery with their owners. |
| Running an agent | Runtime, Runtime.Protocol | The protocol describes what drivers receive and return. The session, choosing who takes over and account limits stay in Runtime. |
| Provider accounts | Accounts | A host signs in, reads accounts and adds up what the turns used through the drivers alone. It starts the programs. Runtime decides [which account](145-accounts.md) takes the work. |
| Extension points | Extension, Extension.Services, Plugins, Plugins.Protocol, Plugins.Connections, Plugins.Packages | Plugins can add services, platform implementations, drivers and views. Formats and tool connections can travel without the service. |
| Model drivers | Driver.Protocol, Driver, Driver.Acp, Driver.Claude, Driver.Codex, Driver.Grok | Each adapter owns its maker's dialect. Driver.Protocol speaks [MCP from either side](165-mcp-tools.md), also for plugin formats and programs outside Daoris. |
| Composition | Host, Drivers, Desktop, Views, Page | The host loads extensions. Views projects facts for this client. The page owns interaction with the host. |
| Reusable interface | UI | React components and styles. The caller supplies the data and actions. |
| Documents | Documents | Readers and writers for the page and for agents. No UI or host dependencies. |
| Tools | Doctrine, Capture, Views.Generator | Doctrine travels as a .NET tool with its canon. Capture and the view generator serve this tree. |

Tests travel with the responsibility they exercise. Keep machine comparisons separate from the library tests.
Shared test inputs include linked files from imported props. After moving Kernel, two links in Wiring.props
still named the old folder in nine suites. Check these links as well as project references.
[Journal](../../examples/extensions/Daoris.Example.Journal/) follows the same events as the desktop and
answers agents through the kernel. Echo, Headroom, Journal, Daybook, Scribe and Paper build against a package feed. The example repositories and scripts are
inputs for the tools. The tools that set up this checkout must work before the product has been built.

## What worked in an independent consumer

- A console project restored Commands, Hal.Git and Hal.Wsl from a local feed. Reading arguments
  preserved spaces. The first repository open loaded native Git and returned the checked-out revision.
- A second project referenced only Hal.Windows. It opened the repository, obtained the WSL implementation,
  started a program which started a child, and released the group. Both processes ended. Keep this one
  process owner for callers using the complete platform.
- The installed doctrine tool applied its embedded entries to a copy of an example and checked the managed
  content and word budget without the desktop.
- A consumer installed the component tarball with React. The page could use all the groups it needed.
  The declarations must resolve in NodeNext as well as in a bundler. The packaged stylesheet covers all
  groups. The desktop keeps its source imports so it can include just the sheets it uses. Changes to
  component source now invalidate the page tests, including modules loaded dynamically through Vite.

The size and duplication reports now include the component library. Its component examples count there.
Shared form controls keep the counter and edit state in one hook. An option list renders the same rows
and ID its keyboard navigation uses. Both hierarchical pickers use one trigger. The Git unit now opens a
physical registration while Copies checks the return path against the lease. These jobs need different
information. The size report includes the existing checkout and recovery work in the Copies baseline.

## What became independent

[Documents and driver contracts](142-independent-consumers.md) now have consumers outside the product.
The page can share a readable rendition with an agent. A native driver can use the [driver packages](143-drivers-and-formats.md),
and a desktop or console can bring its own ACP tools into the process it starts.

Keep the decision to share a file with the caller. Keep permissions, session ownership and scheduling
in their existing services. Chat and the document reader now use the [same Markdown structure](143-drivers-and-formats.md).
The surface supplies actions for files, links and code. The [panel contract](88-plugin-displays.md) now serves both the host and independent extensions.
