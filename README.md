# ![logo](docs/assets/daoris-logo.svg) Daoris (道衍)

**Daoris is where AI agents from many makers work for one person, and work together, on any of that person's
projects** ([what it is for](docs/purpose.md)). Daoris is an Agent OS on the person's desktop.
The person can bring a question, some material to work with or an outcome they want. Each agent's role
and the person's settings govern what it may do (D39).

> 道衍 (dàoyǎn), *propagation and unfolding*: doctrine flows into repositories, and their refinements evolve the canon.

[The current plan](ROADMAP.md) says what comes next. [The archive](docs/task-archive.md) links each delivery to its evidence.
See [the project map and package commands](docs/rebuild/140-packages.md) to work on Git, WSL or command lines independently.
The first redesign follows [one request across agents](docs/rebuild/57-renewal.md).
It uses a draft announcement to test how agents handle a change of mind, independent checking and a restart.
[The earlier runs](docs/rebuild/55-own-work.md) used software development as their example. Repository
registration, checks and landing belong to that use of Daoris.

## Open the desktop on Windows

If you have the Windows x64 zip, extract the entire folder and open `Daoris.exe`. It includes .NET and uses
the WebView2 Runtime. [Start](docs/Start.md) covers first use, upgrades and a window that does not open, in Chinese and English.

To build a local preview from source, use Node 26 and the .NET 10 SDK. Run these in the checkout.

```powershell
npm ci --prefix src/Daoris.Page
dotnet run --project src/Daoris.Desktop
```

To make a zip instead, follow the dependency install with `node tools/desktop.ts 0.0.1-preview.1` on Windows.
It publishes a self-contained desktop, checks an extracted copy, then writes the archive and its SHA-256 checksum
to `publish/` or the folder you pass after the version. [The release rehearsal](docs/rebuild/232-desktop-distribution.md)
explains what is checked.

In **New chat**, pick a companion or a team, then write a message. Files and projects are optional.
Settings holds the accounts and roles. With Claude Code installed and signed in, [adding an account by name](docs/rebuild/197-independent-desktop.md)
is all it takes to begin. The default home is `%LOCALAPPDATA%\Daoris-Rebuild`. Set
`DAORIS_HOME` to keep another project's desktop data separately. This build uses record version 47.
For records from versions 42 through 46, close the earlier desktop and open the new one. Choose **Import** to
copy the work to a separate folder. Keep the original for the earlier build. [What comes along](docs/rebuild/227-bringing-an-earlier-home.md)
also explains how to choose a destination yourself.

### The Electron desktop

[apps/desktop](apps/desktop/README.md) is the beginning of an Electron desktop. Its window shows the catalog of the
[component library](packages/ui/README.md) and nothing of the work yet.

## Use Daoris from a terminal

Close the desktop. In the folder you extracted, with the same `DAORIS_HOME`, run

```powershell
.\daoris-host.exe serve --seat console
```

Type `help`, `open workspace` or `watch home`. Use `quit` before opening the desktop again. Other pages write its commands
as `daoris-host`. In a checkout, write `dotnet run --project src/Daoris.Drivers --` in place of that name.
The [console guide](docs/rebuild/51-surface.md#3-console) covers commands, JSON lines and retries.

## Add to it

*Settings → Extensions → Add from a folder* takes a plugin with tools and skills, or native code that brings a model
provider, a service, a window panel, a plugin format or the system layer itself. [The examples](examples/README.md)
show how to write each, outside this repository too.

## The doctrine command

`daoris` is one C# executable (`src/Daoris.Doctrine`) with two commands, both offline, with no service and no runtime
dependency:

```sh
daoris apply    # write the help block into the brief, the entries into .claude/skills/, and daoris.lock
daoris check    # managed parts match the lock; no private names; links resolve; the brief is within budget
```

A repository declares itself in `daoris.json` (its paths, the brief's budget, the private-name scan's
inputs, its own entries). The block sits between `<!-- daoris:begin -->` and `<!-- daoris:end -->` in the brief, which is
otherwise the repository's own text. Details: [the doctrine area](docs/areas/doctrine.md).

## This repository

Node 26 and the .NET 10 SDK. Work on Daoris itself happens in a Git worktree beside the main checkout, made with `git worktree add`.
From inside it `node tools/worktree-setup.mjs` installs the page, copies the files Git does not carry and restores the solution. It refuses the
main checkout, where the two commands above do. `dotnet build Daoris.Rebuild.slnx` builds everything;
`node tools/rebuild-checks.ts` is the check set for a landing. [The brief](AGENTS.md) is what a session started in the checkout reads, and
[the docs router](docs/README.md) says where the rest is.

MIT licensed.
