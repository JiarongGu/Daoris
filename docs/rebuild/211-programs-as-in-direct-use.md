# 211. Programs that find what they find in direct use

An agent on this Windows machine was started with `SystemRoot` and a search path. It had none of the person's own instructions, skills, plugins or tool servers, and
Daoris told the person that there were none. PowerShell found no program by its name, NuGet failed, and temporary files went to the folder of Windows. The same account in
a distribution of Linux had none of these problems. A review of everything that can be replaced around the core found this and six smaller faults on the way from a program's
start to its result. This serves goals 4, 7, 8, 10 and 11 in [the purpose](../purpose.md).

## One environment, read at every start

The host used to read the person's environment as it opened and hand it to each service. Sessions and accounts had a second way for the search path alone. Now
[Hal](../../src/Daoris.Hal.Service/Programs.cs) answers `proc.environment@1` with all of it, for this system as it already did for a site, and reads it anew each time. The
handed value, the second way and every parameter that carried them are gone.

| Program | Before | Now |
|---|---|---|
| An agent's session | `SystemRoot`, and the search path as it is | the whole answer |
| An account's sign-in and check | the same | the whole answer |
| A repository's setup, a check, a landing command, a plugin, the terminal | the path and the profile folders from when Daoris opened | the whole answer, as it is now |
| Daoris's own Git | the path from when Daoris opened | what the system needs, and the path |

What an account, a role or a plugin sets still goes over it. `ProgramEnvironment.Bare` is what Daoris's own Git takes, so a person's global Git configuration still does not
change what Daoris writes.

[WindowsPlatform](../../src/Daoris.Hal.Windows/WindowsPlatform.cs) names each variable: the search path and the extensions of programs, the shell, the temporary folder, the
person's and the programs' folders, the names of the user and the machine, the proxy and the certificate files, and [where their tools are](#where-the-persons-tools-are). A
variable that is not named stays with Daoris, since it can hold a token.

A proxy address can hold a password too. It is handed on because nothing reaches the network without it. **It is also written down:** Hal's answer and the act of each start
are messages, so the address stands as it is, password included, in the record in Daoris's home on this computer. The same holds at a site, and for whatever an account's
`env` sets. A proxy that takes its sign-in from the system, or a local one that adds it, keeps the password out.

This changes [D41](../decisions/D41.md), which kept the profile folders from a session. An agent the person starts has them, so goal 7 asks for them here. What the decision
rejects, the whole environment of the desktop, stays rejected.

### Where the person's tools are

The first list had the folders and not the tools. A JDK named only by `JAVA_HOME`, a Go or pnpm folder moved to another drive, or a Git Bash outside its usual place was
found in direct use and not by an agent. [ToolVariables](../../src/Core/Daoris.Hal/ToolVariables.cs) now names the variables that hold the folder of a common tool or of what
it fetched, such as `JAVA_HOME`, `DOTNET_ROOT`, `GOPATH`, `CARGO_HOME`, `PNPM_HOME` and `ANDROID_HOME`, and the `XDG_` folders. Windows and a distribution hand on the same ones. Windows
adds its own. [Assembly](../../src/Daoris.Drivers/Installed.cs) supplies extra paths named by the drivers, including the Claude driver’s `CLAUDE_CODE_GIT_BASH_PATH`. They are part of the one answer, so no further program is started to find them.

| | |
|---|---|
| A variable that was set after Daoris opened | is read from what Windows keeps, the person's before the computer's. One Daoris was started with stands, as in the search path. A distribution is read again on Refresh |
| What an account, a role or a plugin sets | goes over it, as over everything else in the answer |
| `CLAUDE_CONFIG_DIR`, `CODEX_HOME`, `GROK_HOME` | stay out. They choose the account, which is for its settings to do |
| Keys, `SSH_AUTH_SOCK`, and options such as `JAVA_TOOL_OPTIONS` and `MAVEN_OPTS` | stay out. They hold a credential, lead to one or can contain one |
| Daoris's own Git on Windows | takes none of them |

A tool with a variable that is not listed is found by the search path, or by setting the variable in the account's `env`.

### The person's own folder

`ProgramEnvironment.Profile` is the person's folder on whichever system answered, and [SetupReader](../../src/Daoris.Driver/SetupReader.cs) looks for the personal setup there. If a
system names none, each personal part the role chose is listed as unreadable with that reason. It used to be left out without a word.

A Codex thread is found again by [its mark](45-codex-driver.md#the-window-and-its-mark). Of the variables the mark now has only those the settings name. With the system's own
in it, a program installed overnight would have opened a new thread. A conversation from an earlier build reads itself into a new thread once.

## What a plugin makes

A plugin had a store of its own for results. Its files were named by paths of Windows, piled up until the plugin was removed, and could not be opened from Linux by that name.
They now go the way of every other file:

1. The service keeps the file under `attachments` ([KeptFile](../../src/Daoris.Runtime.Protocol/KeptFile.cs)), named after the connector and the tool, and answers with it in `files`.
2. The runtime puts it under `.daoris` in the session's folder and then tells the agent where it is. The text names the same relative place on every system.
3. The entry of the result has the file, so a later session and another maker find it as well.

Any service that answers a door with `files` gets this. A file that could not be kept or placed is told in the result, and the tool's work still counts as done.

The text of a skill names the plugin's folders. An act now says which site its session is at, and the text names them as that system opens them. A connector is still a program
of this system, with this system's paths.

## A watch that takes its time

Opening a watch on files of a distribution waited for the distribution, for up to a minute, in one of the four places Hal has for acts. Four of them held up every file and
every start. The watch is now given at once:

| | |
|---|---|
| `IWatch.Ready` | done when every change from then on is told. A system that watches at once is ready at once. |
| It cannot watch, or did not within a minute | `Ready` fails and the changes end, both with the same reason. The record has `watch.ended@1`. |
| A folder under `//wsl.localhost` | is known by its name. Looking at it first would start the distribution and wait for it. |
| Whether it is missing, a file or closed | is told by the program that watches there |

[LineWatches](../../src/Packages/Daoris.Repositories/LineWatches.cs) waits for `Ready` before it says that a branch is followed. It opens the watches on one share one after the
other, so a share that does not answer takes one of Hal's places and not all of them.

## Whole or not at all, one after the other

- **An extension that fails in one part** is taken out of the system with all its parts. The system is made again from the first contract it changed, without it, so nothing
  that came later stands on it. The list says *Failed* and names no parts. An extension that brings the platform ends the start, also where another of its parts failed.
- **An account whose settings changed** gets its next program only when the last one in the same home has ended. Another home does not wait.
- **A Codex turn that is routed to another model** reports that model and no effort until the model says its own. The level it had was the other model's.

## Not chosen

- **Giving only the setup reader the folder.** The agent would read the person's instructions and still not find their programs.
- **More places in Hal.** It would take one more distribution to fill them.
- **Starting a connector inside the distribution.** A plugin is installed on this system and its command names programs of this system. It would need an installation there.

## Guarded by

| What | Where |
|---|---|
| A real PowerShell finds a program by name, the temporary folder and the person's folder; a token stays out | [WindowsFoldersTests](../../tests/Daoris.Hal.Windows.Tests/WindowsFoldersTests.cs) |
| The tools' folders, also one set since Daoris opened; an account's home and a key stay out | [WindowsFoldersTests](../../tests/Daoris.Hal.Windows.Tests/WindowsFoldersTests.cs), [WslSitesTests](../../tests/Packages/Daoris.Hal.Wsl.Tests/WslSitesTests.cs) |
| Hal's answer follows a change; what is set over it; what Daoris's own Git takes; a slow watch holds up no other act | [HalServiceTests](../../tests/Daoris.Hal.Service.Tests/HalServiceTests.cs) |
| A system without a folder of the person's is told of | [SetupTests](../../tests/Daoris.Driver.Claude.Tests/SetupTests.cs) |
| The next command finds what was installed meanwhile; a door is told the site | [SiteTests](../../tests/Daoris.Runtime.Tests/SiteTests.cs) |
| A plugin's file lies in the folder when the agent reads where; a skill's folders at a site | [PluginTests](../../tests/Daoris.Plugins.Tests/PluginTests.cs) |
| A distribution that does not answer; the reasons, also from a real one | [WslWatchingTests](../../tests/Packages/Daoris.Hal.Wsl.Tests/WslWatchingTests.cs), [WslWatchingRealTests](../../tests/Daoris.Hal.Windows.Tests/WslWatchingRealTests.cs) |
| A share that does not answer leaves the other branches their watch | [RepositoryTests](../../tests/Packages/Daoris.Repositories.Tests/RepositoryTests.cs) |
| An extension that fails halfway | [ExtensionTests](../../tests/Daoris.Host.Tests/ExtensionTests.cs) |
| A changed account and its home | [AccountBookTests](../../tests/Packages/Daoris.Accounts.Tests/AccountBookTests.cs) |
| A route to another model | [StreamTests](../../tests/Daoris.Driver.Codex.Tests/StreamTests.cs) |

## What remains

- A direct look at a file on a share that does not answer still keeps its place in Hal until Windows gives up. Windows offers no way to take such a call back.
- No signed-in session was run for this. That Claude Code, Codex and Grok use the personal setup they are now given on Windows was seen only up to their launch.
- The driver recorder starts makers with what the system needs alone, as before.
