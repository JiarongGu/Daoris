# 197. One program is enough to begin

Somebody has one maker's program on the computer and is signed in to it. They want an assistant of their own, for a
letter as much as for a repository. They should be able to name the account, say what they want and get it. This serves
goals 1, 4, 5, 6 and 8 of [the purpose](../purpose.md).

The desktop already opened with no program at all, and a conversation needed no project. What stood in the way came
between adding the account and the first answer.

## What the person writes

A name:

```json
{ "version": 1, "accounts": { "claude": [{ "name": "me", "env": {} }] } }
```

Accounts in Settings writes the same when the person chooses the program's login. For a new login it can now [give the account its own folder](203-browser-sign-in.md). Everything else has a usual value, and a
value written down goes before it:

| Left out | What is used | Who decides |
|---|---|---|
| The account's home | The folder the maker's program uses without Daoris, such as `~/.claude`, so the sign-in there is this account's | `AccountAccess.SiteHome` of the driver, under the person's folder |
| `PATH` | The person's own search path, read again at every start | the host's [platform](../../src/Daoris.Hal.Windows/WindowsPlatform.cs) |
| The model, with Claude Code | `default`, the name Claude Code has for what it recommends to that login | the driver's card |
| The role | The [starter roles](56-sustained-use.md), cast on whoever is ready | Configuration |

A second account with the same maker needs a home of its own. Without one it is the same sign-in under two names, and
both show the same person. The form gives a second one [its own](201-signing-in-another-account.md). Signing in on the usual home changes the program's own sign-in too, because it is the same one.
An account [at a site](102-execution.md) has worked this way from the start and still takes nothing from this system.

At first only the search path was shared with an agent. Since [note 211](211-programs-as-in-direct-use.md) it finds the person's folders and
tools too, by the names the platform lists. Any other variable stays out of its environment, as [D41](../decisions/D41.md) has it.

## A program that is not there

An account whose program cannot be found says so and takes no work. It does not count as ready, so neither a starter
role nor a choice between accounts goes to it, and nobody else waits for it. Before, it counted as one nobody had
checked, and the first request could be cast on a program that was never installed.

Windows gives a running program the search path from when it was started, so an installer's change did not reach Daoris.
The platform now adds what Windows keeps at the moment, for the computer and for the person, and the three folders where a maker's
installer, npm and WinGet put a program for one person, where they exist. What Daoris was started with stays first.
After installing, opening Accounts or pressing Refresh is enough. The search is repeated only when a person comes to
look. A page that judges its roles after every answer would otherwise start it without end.

If somebody is ready and no starter role can be cast, the reason names the maker and says that a model most likely has to
be named. It used to say that nobody was signed in.

## The window while a long conversation is read

Every message of the page arrives on the window's one thread. Opening a place waited there for the feed, so the window
froze while a long conversation was being read. [ViewsModule](../../src/Daoris.Desktop/ViewsModule.cs) now begins each
message on another thread, in the order they came.

## With one maker, or none of the usual ones

By what each driver's card says:

| What is installed | Starts from a name alone | Work is read by |
|---|---|---|
| Claude Code | Yes | itself, and the result says that its own maker read it |
| Grok Build | Conversations and work | nobody, since its card has no way to only read. The result waits for the person |
| Codex | After a model is named | itself, in the same way |
| A program described in [`acp.json`](120-acp-programs.md) | When its description has `models`, the first of which is used | itself, when the description has `readOnly` |
| Several of them | Yes, when one of them has a model of its own | another maker first |

Codex and a described program tell their models in the account check, and a card is fixed before that. Until the
runtime takes a model from the check, name one in Roles or in the description.

## Checks

- [IndependentTests](../../tests/Daoris.Desktop.Tests/IndependentTests.cs) opens the desktop with every driver it ships
  and a stand-in for Claude Code. From a name alone the person's words become work, are read and are done, and a conversation
  answers with no project. It runs again with two makers listed whose programs are missing, and with the account added
  while the window is open.
- [DescribedTests](../../tests/Daoris.Extension.Tests/DescribedTests.cs) does the same through the built console host with real
  processes and one described program.
- [OwnProgramsTests](../../tests/Packages/Daoris.Accounts.Tests/OwnProgramsTests.cs),
  [HalServiceTests](../../tests/Daoris.Hal.Service.Tests/HalServiceTests.cs) and
  [WindowsFoldersTests](../../tests/Daoris.Hal.Windows.Tests/WindowsFoldersTests.cs) hold the parts, with what a setting names going first.

[The live run](198-conversations-without-codex.md) uses a separate login directory for the ACP program. Checking
every maker's usual home and Claude Code's `--model default` on every kind of login remains open.
