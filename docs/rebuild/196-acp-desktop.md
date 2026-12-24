# 196. A program that speaks ACP, at real work

A team should not depend on one maker. A person who cannot or does not want to use one agent gives the work to another that is
already on the computer. [Note 120](120-acp-programs.md) made that possible with a description. This note is about what happened when a
real program was started from one, and what it took to make its work as clear as that of the built-in drivers. It serves goals 1, 4, 5, 6
and 8 in [the purpose](../purpose.md).

The program is [claude-agent-acp](https://github.com/agentclientprotocol/claude-agent-acp) 0.109.1, the adapter that editors use for Claude Code.
Its description is in [examples](../../examples/extensions/claude-acp/acp.json). Nothing of it is in the code.

## What went wrong, and what happens now

| Before | Now |
|---|---|
| A signed-in account was shown as one that needs no sign-in, because the program offers this client no way to sign in | The program's own word for the account comes first |
| A command and a file that was read were shown as "Terminal" and "Read File" with no input. The program shows a call before its model has written the input | A call is told with all that was learned of it, up to its request or its end |
| Results stood in a Markdown block or as quoted JSON | The block around a whole result is taken off, and plain words stay plain |
| "It is changed.Handed back." Two messages with one of Daoris's tools between them became one | A message ends where a call begins, and where the program gives the next one another id |
| A turn was on `default` | A turn is on `claude-opus-5-6`, at the effort that was set |
| A limit had no end | It ends when the program says |
| The words of a limit were looked for only in the message | They are also looked for in the values beside it. The names of those fields do not count, since another failure can show the state of a limit too |
| A program could only be narrowed by arguments, variables or a mode | It can also be given what it takes with a new session |

A call's later title could also have made it one of Daoris's own. Once a call has a name, only the name counts.

## The account

Some programs have ACP's `auth/status`. It is asked first.

| It says | The account is |
|---|---|
| `authenticated` | signed in, with the name of the active login |
| `unauthenticated` | signed out, and no session is opened |
| `not_required` | one that needs no sign-in |
| `unknown`, an error, or nothing | asked again once a session stands. If it still does not say, a program with a way to sign in is signed in, because it opened a session |

`unknown` is a real answer: codex-acp 2.9.0 gives it in its first moments. It also offers a paid key before the ChatGPT plan. `signInMethod` names the one that is meant.

## What the protocol has no field for

`pointers` says where a program puts two things. Each is a JSON Pointer, so a description needs no code:

- `model`, in an update of the session, is the model that answered. A choice can stand for one, and a program can go to another when the first is
  overloaded. The turn, the size of its context and the next turn use that name. The effort stays with it, unless the name is one the program also offers as
  a choice of its own. Then it is another model, and nobody said at what effort it ran.
- `resets`, in the error of a failed turn, is when the limit ends: a date, or the seconds or milliseconds since 1970.

What is not found there is not known, and nothing is guessed. A choice of another model in the session starts this over.

## A careful role and a reader

`meta` in `asks` and `readOnly` goes with the new session under `_meta`. Claude's adapter takes options for Claude Code there:

- A **careful role** gets a list of tools and a rule to ask for each that reads, writes, runs or fetches. That rule goes before what the person's own settings
  allow. Helpers are not in the list, because not every act of one would be asked about. Neither are plans, because a plan leaves the mode that is promised.
- A **reader** gets `Read`, `Glob` and `Grep`, the person's settings and no tool server but Daoris's.

`other` is not promised, since skills and task lists do not ask. A role that has to be asked about *anything else* cannot be cast on it, and Daoris says so before
the start. The runtime still ends a run that breaks a promise.

## What it does not do

- **A command that asked nobody is told when it is done**, as before. ACP has no word that an input is complete, and this program never says that a call has begun. A command that asks is shown at once.
- The program's quota is not read, only a limit that was reached.
- A message during a turn waits, and a run is always a new session.
- Another model or effort for an open conversation still starts a new run with the conversation as text. The session itself could change both between two turns. The runtime has no call for that yet.
- A program that signs in only at a terminal has to be signed in there first.

## Evidence

[DescribedTests](../../tests/Daoris.Driver.Grok.Tests/DescribedTests.cs) uses the shipped description and lines recorded from the adapter.
[DescribedRunTests](../../tests/Daoris.Driver.Grok.Tests/DescribedRunTests.cs) has the account, the sign-in and the three ways to start.

The driver was also run with the real adapter (2026-12-24). In the place of Claude Code stood a small program that answers its requests, so no account was used and no model
wrote anything. An account check, a sign-in by link, a signed-out account, two turns, a file change that asked, Daoris's own tool, a chosen model and effort, a
limit, an interrupted turn with another after it, and the end all came out as described. The adapter closed by itself each time. The options for a careful
role and for a reader arrived on Claude Code's command line. codex-acp was started with an empty sign-in and was read as signed out.

A [separate desktop run](198-conversations-without-codex.md) used a signed-in account and verified both decisions
on a write against the resulting files. OpenCode was not installed.
