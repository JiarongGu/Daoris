# 117. Your own setup

A person who already works with Claude Code, Codex or Grok has taught it things: instructions, skills, plugins, tool servers
and habits, of their own and in each project. Daoris used to shut all of that out, so an agent here knew less than the same
agent in a terminal. [Goal 7](../purpose.md) says Daoris never holds an agent back more than that. [Goal 4](../purpose.md)
says a reviewer does not start from the instructions of the agent it judges. This note keeps both.

## What a person chooses

Two [settings](39-configuration.md#the-settings) on any role, or on the defaults: `setup.personal` and `setup.project`. Each
lists the parts to bring.

| Part | Is |
|---|---|
| `instructions` | AGENTS.md, CLAUDE.md and rules |
| `skills` | skills, commands and agents |
| `plugins` | the plugins that are switched on |
| `mcp` | tool servers |
| `settings` | variables and habits |

- **Where nobody chose,** everything personal comes, and of a project its instructions and skills. A project's servers, plugins
  and settings start programs. The makers' own programs ask before they run those, so here they wait for the choice.
- **A nearer choice replaces the whole list.** What a list leaves out does not come.
- **A role that reviews** gets only the instructions and skills that its own block names. The defaults do not count for it,
  because the writer has them too. A run that only writes a summary gets nothing.
- **Sign-in, model, effort and permissions** stay with the role and its account. Hooks stay off: one could approve in the
  person's place or start a turn nobody asked for.

## What a person sees

The context of a conversation has a section *Brought along*. For the agent at work it names each thing, whose it is and the
file it came from. What was left out is folded, with the reason. When a second agent takes over, it says what only one of the
two has. The driver reports this when the run is ready, and it is kept in the record of that run ([Brought](../../src/Daoris.Runtime.Protocol/Brought.cs)).

| State | Says |
|---|---|
| `here` | in force |
| `always` | in force although it was not chosen, because the program cannot leave it out |
| `unchosen` | found, and left out by the choice |
| `role` | the role or its account decides this |
| `unsupported` | this program cannot be given it |
| `unreadable`, `failed` | the file or the server did not work, with what it said |

A reviewer is told only of what its role names. A file that cannot be read, or a server that does not start, never stops the
work. The first turn waits up to ten seconds for the servers.

## How each maker gets it

Configuration resolves the lists, the runtime passes them in `RunStart.Setup`, and each driver hands them over in its
program's own way. [SetupReader](../../src/Daoris.Driver/SetupReader.cs) reads the files through the run's own machine.
Nothing reads or copies a sign-in, and no file of the person is changed.

| | Claude Code | Codex | Grok |
|---|---|---|---|
| Instructions | `--add-dir`, with the variable that makes it read their CLAUDE.md and rules. An AGENTS.md goes in the system prompt where there is no CLAUDE.md | the project's by itself, CLAUDE.md where there is no AGENTS.md; the person's as `developerInstructions` | the person's by itself; the project's in `_meta.rules` |
| Skills | `--plugin-dir` | by itself, others by `skills/extraRoots/set`; unchosen ones switched off | by itself, others by `--plugin-dir` |
| Plugins | `--plugin-dir` for each | those of the account's own home | those of the account's own home |
| Servers | `--mcp-config` with the path of the file | `mcp_servers` of the thread | by itself, a project's in `mcpServers` |
| Settings | inline `--settings`, without what the role decides | the ones about how it works | those of the account's own home |

- **Secrets.** A start's arguments and environment are recorded, so a file that can hold a secret goes by its path or over stdin.
- **Another account's home.** An account usually has a folder of its own. The person's own `~/.codex` or `~/.grok` is then read
  beside it. Codex reads its own `config.toml` for that, so its format stays Codex's concern.
- **Grok's folder trust.** The launch always turns it on, because off lets a project's hooks run too. A folder the person trusts in
  Grok is read by Grok itself, and unchosen things there say `always`.
- **Grok's memory.** Where the person turned it on, Grok keeps notes of its sessions and reads them in later ones. A role that did not
  choose `settings`, and a run that only writes a summary, start with it off (`GROK_MEMORY=0`).
- **Described [ACP programs](120-acp-programs.md)** read their own setup. The record says so in one line. They are handed the
  project's servers where the role chose them.

## Old restrictions, looked at again

| Restriction | Now |
|---|---|
| Claude Code starts with no setting source | kept. Opening one brings all of it, hooks and approvals too. Each part comes by its own way instead |
| Codex refuses a home with instructions, servers or plugins | gone. They are what the person wants to bring |
| Codex refuses any allow rule in `.rules` | only for a role that has to be asked or that reviews. Codex would run such a command outside its sandbox without asking. `--ignore-rules` exists only for `codex exec` |
| Codex refuses an instruction file from outside | kept, except for the account's home, the folder and the folders above it |
| Codex refuses settings managed by an organisation | kept. Nothing here can tell what they allow |
| Codex reads no project instructions | gone |

## What it does not do

- Claude Code does not get CLAUDE.local.md, the CLAUDE.md of folders above the project, the servers kept per project in
  `~/.claude.json`, or the connectors of the account.
- Skills handed to Claude Code carry a prefix, as in `.claude:name`.
- The settings, servers and plugins in `~/.grok/config.toml` do not reach an account with another home.
- Grok always reads `~/.agents/skills`. It has no switch for it.
- A choice changes the next run. One that is open keeps what it started with.

## Evidence

The setup cases of [configuration](../../tests/Daoris.Configuration.Tests/SetupTests.cs), [runtime](../../tests/Daoris.Runtime.Tests/SetupTests.cs),
[Claude](../../tests/Daoris.Driver.Claude.Tests/SetupTests.cs), [Codex](../../tests/Daoris.Driver.Codex.Tests/SetupTests.cs),
[Grok](../../tests/Daoris.Driver.Grok.Tests/SetupTests.cs) and [the page](../../src/Daoris.Page/setup.test.ts) cover the choice, the
reviewer, each hand-over and what is told.

On 2026-12-23 the two real drivers opened Claude Code 2.1.356 and codex-cli 0.179.0 on a made-up home and project, signed out. Both
were ready within two seconds with every part chosen, and the personal and project servers had started. What was left out with the
usual choice matched. No turn was sent to a model. Grok 1.0.112 confirmed its switches and folder trust through `grok inspect`. Signed
out it opens no session, so its rules, skill folders and servers of a project have not been seen working in a real one.
