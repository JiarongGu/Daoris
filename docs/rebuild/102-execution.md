# 102 · Where an account runs

A computer can hold more than one system. On Windows a person can have a Linux beside it under WSL, with its own programs,
folders and sign-ins. Some provider programs work better there, and a sign-in on a web page is one of the things that can
go wrong between the two. This note says how an account names the system it lives in, and how everything else follows.

The general word is a site: another system on this computer that Daoris can start a program in. Windows itself is
the usual place and needs no choice. No provider is tied to a site.

## One choice

The account carries the choice. An account is a sign-in, and a sign-in lives in one system, with the program that made it.
A second setting for the place of a session could only disagree with it.

```json
"codex": [
  { "name": "day", "env": { "CODEX_HOME": "D:/accounts/day" } },
  { "name": "hill", "site": "wsl:6f0c…", "env": {} }
]
```

`site` is an id from the list the platform gives. Leave it out for the system Daoris runs on. Everything that already
chooses an account chooses the place with it: a pin, a role's cast, a fallback, the next account at a limit. The page
offers the list as **Runs on** when there is another system and the provider's driver can run there.

- An account at a site can leave its home out, [as one here can](197-independent-desktop.md). It then uses the provider's usual
  place there (`~/.codex`, `~/.claude`), so a person already signed in has nothing more to do. A second account at the same
  site needs a folder of its own, which [the form fills in](201-signing-in-another-account.md).
- A home or another variable can begin with `~/`. It stands for the owner's home at the site.
- The account's `PATH`, if given, replaces the site's. The role's `PATH` names folders of this system and is not carried over.
- The account fingerprint includes the site, so the same folder name in two systems is two accounts.

## A driver says whether it can

`AccountAccess.SiteHome` is the provider's usual home, at a site and here. A driver that leaves it out runs only on this
system, needs a home written down for each account if it has a variable for one, and an account that says otherwise is
refused with the reason before anything starts.

| Driver | At a site |
|---|---|
| Codex | Yes, `~/.codex`. Also signs in by a code |
| Claude Code | Yes, `~/.claude` |
| Grok Build | Yes, `~/.grok` |
| A program [described in `acp.json`](120-acp-programs.md) | Yes, unless it has a `home` variable and its description leaves out `siteHome` |
| A driver with no sign-in, or one from an extension that says nothing | No |

## What Hal does

[`ISites`](../../src/Core/Daoris.Hal/Sites.cs) lists the sites and opens one. A start names one in `StartSpec.Site`. The bus
has the same two: `proc.sites@1`, and `site` on `proc.environment@1` and `proc.start@1`. A platform with no sites answers
an empty list. Nothing above Hal knows what WSL is.

[The WSL package](../../src/Packages/Daoris.Hal.Wsl/WslSites.cs), [composed on Windows](139-wsl.md), does this:

- **List** the registered distributions from the registry, the default first. This starts none of them. The id is the
  registration's, so a rename keeps the account and another installation under the old name does not get it.
  Names are user-defined, so a name alone says nothing about which tools are installed.
- **Open** one by asking its owner's login shell for its environment, because that is where version managers put programs on
  the search path. If that shell never reaches the command, a plain one is asked. Keep the search path without the folders
  of Windows, the home, the locale, the proxies, [where the owner's tools are](211-programs-as-in-direct-use.md#where-the-persons-tools-are) and little else. A reading is kept until somebody asks again, which
  Refresh and Sign in do. A failed one is not kept. Opening can take a minute when the distribution is stopped.
- **Start** through `wsl.exe -d name --exec`, which hands arguments on unchanged, but refuses the whole start for one empty
  argument (`E_INVALIDARG`). Each argument therefore travels behind a `=`, taken off inside. The environment travels under
  names of Daoris's own, off the command line, and is given its real names inside. The program gets exactly those variables.
- **End** what it started. Windows does not hold the processes of a distribution, and ending `wsl.exe`
  leaves what has a session of its own running.
  Each start therefore carries a mark in its environment that its children inherit. Where the site's
  `env` can restore signal handlers, a shell waits for the program and reaps the marked tree on exit
  or hangup. A normal exit then needs no further Windows program. Watches share this site reading.
  On an unread site or with older tools the host looks for marked processes on exit instead. A group
  retries a failed end. Unfinished cleanup and marks left by an earlier host are checked at the next
  site reading. A process that changes user can be beyond the original user's reach.

## Daoris's tools at a site

Claude Code and Codex are given Daoris's tools on their own input and output, so nothing about a site matters to them. A program that
speaks ACP starts each tool server itself, as a child of its own. On this system that child is a program of Daoris's and a pipe leads from
it. A site has neither.

There the child is `/bin/sh`, and the run starts a second `/bin/sh` at the same site once the program has answered. The two meet at a pair of
FIFOs in a folder of their own under `/tmp`, which is removed as soon as they have met. Each only passes lines on
([`SiteLine`](../../src/Daoris.Driver.Acp/DoorLine.cs)). Requests come to the same place as on this system, so the role's rules and the
decisions are the same ones. When either side ends, the other learns it at once, and the second shell has its own group, which the run ends.

Two other ways were left. A program of this system can be started from a distribution only where its owner allows that, and
an agent that trims its servers' environment can break it, which Orca had to repair. A local address of this system is not reached from a
distribution in the usual network mode, and Orca avoids forwarding between the two as well, with a `wsl.exe` stream of its own.

## Names of folders

The record, the settings, a session's folder and every message keep the names of the system Daoris runs on. A path takes the
site's name only where it is handed to a program there, and is turned back where the program reports one.
[`SitePaths`](../../src/Daoris.Hal.Calls/Sites.cs) holds the pairs of folders both systems reach:

| Here | There |
|---|---|
| `C:/work` | `/mnt/c/work`, or wherever that drive is mounted |
| `//wsl.localhost/Garden/people/me` | `/people/me` |

A folder the site does not reach refuses the start and says so. No other folder is tried. A message names a site as the list
does, such as `WSL: Ubuntu`. Its id is for the settings and the record.

[`RunMachine`](../../src/Daoris.Runtime/RunMachine.cs) does this for a session: its folder, its variables and the
pictures given with an entry on the way in, and the files of its acts on the way out. [Materials](103-materials.md) are placed in the
session's folder under this system's name and named to the agent by a relative path, so they need nothing more. A
terminal command runs at the same site as the session's agent.

## A session keeps to its site

`run.opened` records the site. The provider's own session lives in that system's files, so its mark is used again only
when the account, its fingerprint and the site are all the same. Any other opening starts a new provider session and
sends Daoris's own context, as a change of account already does. Nothing of the person's conversation is lost.

## Signing in

The provider's program runs where the account lives, and the person's browser is on this system.

1. **On a web page.** Codex names an address to open. After the sign-in, the page sends the browser to an address on this
   computer that Codex is listening on. It picks the port each time and names it only in the page's own address. WSL normally
   carries that from the Windows browser to the distribution, and the account finishes by itself.
2. **If that last page does not open**, its address still shows in the browser. The person copies it into the field under the
   link, and Hal asks for it from inside the site. It is accepted only as the end of this sign-in: the same port,
   path and `state`, on this computer. It goes to the program on its input, never on a command line, and is not recorded.
3. **With a code.** The person opens the provider's page and types the code. Nothing comes back to this computer. The provider can
   refuse this for an account, and the message then points back to the web page.

The card also takes a code that [the page shows](201-signing-in-another-account.md), for a driver that can pass one on.

Cancel ends the program with everything it started, which also frees its port. A sign-in never moves to another
account, provider or system by itself. Codex offers the code on Windows too.

| What went wrong | What the account says |
|---|---|
| The site is no longer registered | Choose another, or install it again |
| It could not be opened | What the system said |
| The provider's program is not found there | Install it there or set the search path, then refresh |
| The home is a folder of this system | It must be one of the site |
| The pasted address belongs to something else | Copy the address of the page that did not open |

A start at a site always succeeds on this system, so a session learns from the end why nothing ran. `RunMachine.Unanswered`
reads the exit code: 127 is a program that is not installed there. 126, or an end of `wsl.exe` itself, comes with the last
words that were printed. A terminal command shows the same words and the code in its own output.

## Limits

- Use of memory and processor counts `wsl.exe` alone. What runs in the distribution is not measured.
- A program that changes its user, as `sudo` does, can leave the reach of the cleanup.
- A site's variable names must be names a shell accepts.
- A repository inside the distribution needs a Git there. That one works on [the files](154-wsl-files.md), and this system's Git on the
  references, through the network name. Each is told to trust that folder for its own process. No setting is changed.
- The account fingerprint holds the identity the provider reported ([note 44](44-limits.md)), which is not known after a
  restart until the account is read. A message sent before that opens a new provider session with Daoris's own context.

## What a real distribution has shown

`WslRealTests` holds the contract against the default distribution. It starts that distribution, so it runs only when asked,
with its files in the folder of `_fixtures` that is named. It writes nothing inside the distribution.

```sh
DAORIS_WSL=site-check dotnet test tests/Daoris.Hal.Windows.Tests --filter "FullyQualifiedName~WslReal"
```

On 2026-12-23, with WSL 2.3.26 and Ubuntu 24.04, it covered a folder with spaces, Chinese and an apostrophe, files seen from
both sides, awkward arguments and variables, both output streams, exit codes, an ask to stop, the cleanup, the owner's home by
its network name, and a local address reached from Windows and from inside. The host was also run whole, with a stand-in for
`claude` in the distribution: reading the account, a session, terminal commands, a restart that takes the provider's session up
again, and a crash whose leftovers the next host ends.

`AtSiteTests` runs the host whole with a stand-in for Grok Build and for a described program in the distribution: the account, a session, a
command allowed and one refused, and the result handed back through Daoris's tools. The stand-in gives its tool server an empty environment.
Sessions work in a folder of a Windows drive and in one of the distribution's own, which the case makes under `_fixtures` in its owner's home and removes.
It runs where `DAORIS_WSL` is set, as above, in `tests/Daoris.Extension.Tests`.

An actual sign-in and an actual provider program are still to be tried. So is a distribution whose login shell is not `bash`.

## Taken from Orca

Orca at `3e8ba6e3bf3` runs Codex in WSL and has met these cases. The `--exec` form, the login shell and the registration id come
from its code ([notices](../../THIRD-PARTY-NOTICES.md)). Daoris differs in three ways. The account decides the place, where
Orca has a setting for the project. The mark covers children that leave their process group. The pasted
address is asked for by whatever the site has, `curl`, `wget` or its shell.
