# ![logo](docs/assets/daoris-logo.svg) Daoris (道衍)

**Daoris is where AI agents from many makers work for one person, and work together, on any of that person's
projects** ([what it is for](docs/purpose.md)). It is a desktop application. It gives no rules: what binds an agent is
its role's setting (D39), and what it adds to a repository is help: where things are and what to read when.

> 道衍 (dàoyǎn), *propagation and unfolding*: doctrine flows into repositories, and their refinements evolve the canon.

The product was rebuilt as an Agent OS, layer by layer from the microkernel out, and the rest of its work goes by the
purpose's goals (`ROADMAP.md`, one design note per slice in `docs/rebuild/`).

## Use Daoris from a terminal

Close the desktop and run `daoris-host serve --seat console` with the same `DAORIS_HOME`.
Type `help`, `open workspace` or `watch home`. Use `quit` before opening the desktop again.
The [console guide](docs/rebuild/51-surface.md#3-console) covers commands, JSON lines and retries.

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

Node 26 and the .NET 10 SDK. `node tools/worktree-setup.mjs` sets up a tree; `dotnet build Daoris.Rebuild.slnx` builds it;
`node tools/rebuild-checks.ts` is the check set for a landing. [The brief](AGENTS.md) is what a session started in the checkout reads, and
[the docs router](docs/README.md) says where the rest is.

MIT licensed.
