# 74. A session changes hands

[Goals 1, 3, 4 and 8](../purpose.md) require the next agent to get the
work, the decisions already made and enough context to continue. This
time the test of [the driver boundary](72-drivers.md) was a real third
provider. [D59](../decisions/D59.md) records what the exercise changed.

## A library notice

A script at the ordinary console asked two editors to write a notice for
Sunday at 15:30 in 桂花厅, one line in Chinese and one in English. The
first editor had to invent a four-character passphrase. Neither the brief
nor the second editor's role contained the answer. There was no repository.

1. The first run of session 177 used Claude Sonnet 5.6 at medium effort.
   Its `hand_over` supplied 月落书香 and left the writing to the next editor.
2. Grok 4.7 at low effort took the second run of **that same session**.
   It received the plain window and continuation. Through `hand_back` it
   returned the following two lines.

   > 周日 15:30 桂花厅读书会，口令：月落书香。
   > Sunday 15:30 reading at 桂花厅, passphrase: 月落书香.

3. A separate reader, GPT-6.3 Astra at high effort in session 335, passed
   the two lines, time, place and four characters. The task completed with
   no questions to the person. Reopening the host recovered the original
   handover, return and verdict. The console script checks the result on
   the task before opening the two session views.

This used configured roles and a named successor. It proves a turn-boundary
handover. It does not demonstrate live migration of a running provider or
replace the [person's window run](../../ROADMAP.md).

## Which decisions belong inside

The [cast and account binding](../../src/Daoris.Runtime.Protocol/Cast.cs),
harness and limit steps belong to the shared vocabulary. Configuration
reads settings and resolves an account. [Runtime](41-runtime.md) decides
when to use that account, when a helper or summary needs a new resolution,
and whether a candidate can carry this session. A different provider gets
its own environment. No provider's resume handle goes to another one.

Handovers, manual moves and limit changes use the same move plan. The
role names possible successors. An automatic handover avoids a provider
and model that already took a turn. Account changes alone do not give
an agent a new skill. Independent readers instead compare model families.
A move must retain read-only capability and cannot take a reader to a new
family it should avoid. A fallback reader changing accounts on the same
family still reports the fallback. Tests exercise a move to an eligible
third family as well.

A card states what the driver can always intercept. A particular native
operation can also ask for a decision. The runtime routes either case to
the existing gate. A driver which only observed the operation records it.
This distinction was missing when only the two earlier providers were
installed. The kernel and the work service needed no new routing.

## Which details belong outside

- [Daoris.Driver](../../src/Daoris.Driver/) owns the common line transport,
  cancellation, stream tap, [JSON field readers](../../src/Packages/Daoris.Driver.Protocol/DriverFields.cs)
  and the shared MCP result and tool descriptions.
  The transport uses the machine supplied for the run. A provider with
  another transport can implement `IDriver` without using these facilities.
- [Daoris.Driver.Acp](../../src/Daoris.Driver.Acp/) owns the ACP session, its run
  and its tool server. [Any described program](120-acp-programs.md) uses the same ones.
- [Grok Build](../../src/Daoris.Driver.Grok/) uses ACP over
  `grok agent --no-leader stdio`. Its [dialect](../../src/Daoris.Driver.Grok/GrokDialect.cs)
  holds what it says beside the protocol. Configure the account's `GROK_HOME` and
  a search path with `grok`. The tool server reuses the installed host. Discovery checks cached authentication.
  An empty home can list models too. Sign-in uses the device link. What it brings of the person's
  and the project's setup is [the role's choice](117-your-own-setup.md).
- Grok starts the shared part's MCP executable as a child. It forwards stdio
  through a per-run named pipe. The parent uses the same role doors,
  argument validation and decisions as other runs. The ACP tool echo
  creates no second act. The driver waits for both model configuration and
  the server's ready event before opening the turn. An early prompt in
  the initial probe missed the tool. The next probe read the test card.
  Only the current role's offered doors share that path. Cancelling a turn
  answers its pending permissions and releases its outstanding MCP call.
  A test interrupts a real pipe call, uses the next turn, sends a late result
  and disconnects the pipe. The run reports the loss.
- [Installed](../../src/Daoris.Drivers/Installed.cs) and its
  [references](../../src/Daoris.Drivers/Installed.props) select the adapters
  for the window and console. The solution and census also name the build
  and test projects. The page, host, work service and kernel have no Grok
  branch.

The installed CLI tested here was Grok Build 1.0.112. Grok can write and
take over ordinary work. Its card offers plain reseeding, no private warm
resume, no mid-turn message and no read-only or restricted launch. A role
requiring a read-only check needs a driver that provides one. The adapter
reports the confirmed model and effort. Plan percentages were unavailable.
An explicit `rate limited` prompt error enters the existing limit policy
with no reset time. This case uses a fixture. The live run did not hit a limit.
A prompt error with ACP's code -32000, which asks for a sign-in, is a lasting
[outage](41-runtime.md#failures). Every other prompt error is a plain provider failure,
since neither its code nor its message says whether waiting would help.
