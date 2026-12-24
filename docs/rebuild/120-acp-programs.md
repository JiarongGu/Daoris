# 120. An agent that is already on this computer

[Goals 4, 7 and 10](../purpose.md) ask for a team of several makers, tools a person can add, and a system that does not
grow with each of them. Many agents already speak [ACP](https://agentclientprotocol.com), the protocol editors start
them with. A person who has one should be able to say how it is started and then give it work. No one should have
to write a module for it.

## What the person does

They write `acp.json` in a folder and add the folder under *Settings → Extensions*, as any other extension. From the next
start the program is a provider: it has a card under Accounts, its models can be picked, and a role can be cast on
it. [examples/README.md](../../examples/README.md#a-program-that-speaks-acp) goes through this with
[OpenCode](../../examples/extensions/opencode/acp.json). Two fields are enough:

```json
{ "name": "opencode", "command": ["opencode", "acp"] }
```

Such a program works for roles that allow everything. Every other field says something that the protocol leaves open:

| Field | Says | Without it |
|---|---|---|
| `version` | what the list shows | `1` |
| `environment` | variables for every start, under those of the role and the account | none |
| `models` | names to offer before an account was read, each alone or with [what is known of it](190-agent-models.md). The first is the model of a role that names none. Exactly one is also the program's fixed model, if it offers no choice | what the account check finds |
| `eachModel` | that the account check puts its session on each model in turn, to read the efforts each has | only those of the model a session starts on are known |
| `family`, `families` | whose the models are, for all of them or by how a name begins | each model counts as a maker of its own |
| `home` | the variable that holds its sign-in folder, so each account can have one | the accounts share the program's own |
| `siteHome` | where it keeps its sign-in when that variable is not set, here and in a Linux beside Windows, such as `~/.plot` | with `home`, each account has to name its folder and runs only on this system |
| `signIn` | a command that signs in by link | ACP's `authenticate` |
| `signInBrowser` | with `signIn`, use the link the command hands to `BROWSER` on this computer ([203](203-browser-sign-in.md)) | read the printed link |
| `signInPaste` | the `signIn` command also reads a code copied from the page, one line on standard input | leave its input alone |
| `signInMethod` | which of the program's own ways to sign in ACP's `authenticate` uses, by its id | the first that needs no terminal |
| `tools` | how it joins a server's name and a tool's, as `{server}` and `{tool}` | the three usual ways |
| `limits` | words of a failed turn that mean the account has reached a limit, in its message or in the values beside it | such a turn is an ordinary failure |
| `pointers` | [where the program says](196-acp-desktop.md) which model answered (`model`) and when a limit ends (`resets`), each as a JSON Pointer | the turn shows the choice that was set, and a limit has no end |
| `asks` | how it is started for a role that does not allow everything | it cannot take such a role |
| `readOnly` | how it is started to read and judge | it cannot review |

A field that is unknown or wrong refuses the folder and names the field. Reading a description starts nothing.

## Two promises, and who keeps them

The [card](../../src/Daoris.Runtime.Protocol/Driver.cs) already had both: classes of acts that wait for a decision, and classes a
reader has. A description makes them in `asks` and `readOnly`. Each names its `classes` (`read`, `write`, `run`, `fetch`,
`other`) and what sets the program to that: `arguments`, `environment`, a session `mode`, or `meta`, which goes with the new session under
ACP's `_meta`.

Nothing in the protocol lets Daoris check such a promise beforehand, so it is held to it while it works. The runtime
ends a session whose program did an act that should have waited, or one a reader does not have, as it does with every driver.
The session is put into the mode before its first turn. If the program does not offer it, the run does not
start, and if it leaves it later, the run ends. `readOnly` cannot list `write`. The variables of a start go over the
role's own, because the promise rests on them.

`families` guards the third promise, that a review goes to another maker. OpenCode serves `anthropic/…` models. Without the
entry a reader on one would count as independent of Claude Code.

## Where the parts are

| Part | Has |
|---|---|
| [Daoris.Extension](../../src/Daoris.Extension/Extension.cs) | `IDescription`: a file name, and what a text of that kind describes. [Host](../../src/Daoris.Host/Extensions.cs) copies, lists, switches and removes the folder as it did, and knows no format |
| [Daoris.Driver.Acp](../../src/Daoris.Driver.Acp/) | the session, the run, the tool server and the account check of any ACP program, and the driver of a described one |
| [AcpDialect](../../src/Daoris.Driver.Acp/AcpDialect.cs) | the places where a program differs from the protocol. The defaults are the protocol's own |
| [Daoris.Driver.Grok](../../src/Daoris.Driver.Grok/) | Grok's dialect, start, card and sign-in. The rest of it moved to the shared part, and there is no second ACP client |

Accounts, permissions, tools, plugins, handovers and limits needed nothing new. An account is checked by opening a session
and asking what it offers. A program that can say whether it is signed in is asked that first. Nothing is prompted. Daoris's tools and those of the installed plugins reach the program as one MCP server.
Its call to one of them is decided once, as a door. Only a call with exactly the full name of an offered tool counts as one, and never
one the program calls a command or an edit, since the agent writes that title itself. Once a call has a name, no title counts.

## A check and a run

Both start the program, greet it and open a session. [AcpExchange](../../src/Daoris.Driver.Acp/AcpExchange.cs) has how a line is written, read and declined
for both, so one program is met one way:

- A line that is no message is passed over. A run also keeps it on record.
- A request the program makes before it replies is answered at once. It may wait for that.
- The description's `environment` is under the same variables of the account, the role and the workspace, so both find the same sign-in.
- A program of another protocol version works for neither. The check fails, and the run ends before its first turn.

Some differences are meant. A check is given nothing of `asks` or `readOnly`, which hold for a role and not for an account. It starts in
Daoris's own folder with no tool servers, and removes the session it opened if the program can.

## What it does not do

- The program's own configuration, instructions and servers come as the program finds them. ACP cannot narrow them, so of a role's
  [setup](117-your-own-setup.md) choice only the project's tool servers count here. The record says that the program reads its own.
- A run is always a new session with the conversation as plain text. `session/load` and `session/resume` are not used.
- A message sent during a turn waits for the next one.
- In WSL ([note 102](102-execution.md)) the `command` is looked for on the distribution's own search path, so it has to be a name both systems know.
- A program that signs in only at a terminal has to be signed in there first.
- Without `pointers.resets` a limit has no reset time, and the usual pauses apply.
- A question the program asks through ACP's forms is not offered. The agent asks with Daoris's own tools.
- If the tool server's connection drops, the run ends. The program is not asked to start it again.
- A name that another driver has is refused at the next start and named there, not when the folder is added.
- Starter roles use the program only after the person gave it an account.

## Evidence

[One case](../../tests/Daoris.Extension.Tests/DescribedTests.cs) installs the OpenCode example in the real console
program. A [stand-in](../../tests/Daoris.Testing/AcpStandIn.cs) takes the place of OpenCode as a real process. The case reads the account and
its models, gives a role that may not run commands a task, and sees the command refused, the mode, model and effort in
force, the result handed back through Daoris's tool, and the tokens and cost on the turn. Then it removes the folder.
Grok's forty recorded cases pass on the shared session as they did on its own.
[Another](../../tests/Daoris.Driver.Grok.Tests/RunTests.cs) puts one program before a check and a run, and compares what they say of it.

The stand-in speaks as OpenCode's documentation and the ACP schema describe, both read on 2026-12-23. OpenCode itself is not
installed here and was not run. A first real run should confirm its tool names, its modes and the order of its notices.
[Note 196](196-acp-desktop.md) has the first program that was really started.
