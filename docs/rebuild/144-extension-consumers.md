# 144. Services and panels outside the checkout

A person asks an agent what a session delivered. The agent can ask a journal service. The person
can read its panel even when no agent is running. Both answers should come from the same session
events, including after a restart. This is one use of goals 1, 6, 8 and 10 in [the purpose](../purpose.md).

## Start at the record

[Journal](../../examples/extensions/Daoris.Example.Journal/) used to get its event reader, kernel
handle and display types by referencing the entire Views project. That also pulled in scheduling,
admission, checkout and delivery services. The host already runs them. What a plugin needs is the
contract of each part it actually supplies or observes.

| What an extension wants to do | Reference | What stays with the host |
| --- | --- | --- |
| Read, take or intercept on the bus | Extension.Services | Starting and stopping contributions |
| Use a machine operation over the bus | Hal.Protocol | Supplying the platform and running the HAL service |
| Interpret a place or a cast obstacle | Configuration.Protocol | Reading settings, matching roles and applying overrides |
| Follow or replay session events | Runtime.Facts | Running sessions, retrying, choosing a model and deciding how to compact |
| Explain what an agent has before it, or plan a handover | [Runtime.Context](163-context-package.md), and `SessionWindow` in Runtime.Facts for the reply to `session.context@1` | Choosing the agent, running it and writing the change down |
| Read part of a long output or file | [Passages](177-going-back-to-the-original.md) with a lease of Hal.Calls | Keeping the output, and deciding who may open it |
| Follow tasks and what they bring back | [Work.Facts](161-work-facts.md) | Starting agents, checking and landing their work, and answering the `work.*` doors |
| Show a panel from those events | Views.Display | Watches, ordering, navigation, rendering and recovery |

The kernel can also run in an extension's own tests. Its implementation still owns the record,
permissions, claims and scheduling. The platform is supplied when the caller assembles it.
A driver that just answers a turn continues to use Runtime.Protocol without the kernel or SQLite.

The [Daybook tests](../../examples/extensions/Daoris.Example.Daybook/tests/) exercise interception,
scheduled writes and replay with the service in the test process. A scheduled message is accepted
with its due time. Its receipt still distinguishes that from immediate admission.

## What crosses the boundary

- [Place and Scope](../../src/Packages/Daoris.Configuration.Protocol/Place.cs) give a room the
  same identity in a saved event and a settings file. Choosing files for that place, looking up a
  repository's registration and checking a caller's access still belong to Configuration.
- [SessionFact](../../src/Packages/Daoris.Runtime.Facts/Facts.cs) is the same reader the runtime
  uses to recover. The event names and serialized bodies did not change. Runtime still decides
  which entries go into a span. Its consumers receive the entry numbers.
- [DisplaySource](../../src/Packages/Daoris.Views.Display/DisplaySource.cs) describes how to fold
  a stream of facts into a panel. The desktop and a panel author use the same block formats,
  translated phrases and JSON options. [Displays](../../src/Daoris.Views/Displays.cs) owns each
  running contribution. A service without a panel does not reference Views.Display.

## Reproduce the boundary

Use the [local feed](140-packages.md) and [extension instructions](../../examples/README.md).
Copy Echo, Headroom and Journal with Extension.props to a directory outside the source tree.
In a checkout each example declares its project references once. The props file uses their assembly
names for packages when DaorisVersion is set. The host supplies those assemblies at run time.
If an extension has other dependencies of its own, include those in its installation folder.

Install the examples from their output folders. With Echo assigned to a role, a completed session
appears in Journal. Reopen the home to see the panel replayed from the record. Removing Journal
removes the panel and leaves Echo installed. Headroom changes the capacity the host reports until
it is removed. These are the same checks as [the installation tests](../../tests/Daoris.Extension.Tests/InstallTests.cs).

Rebuild native code against the new assemblies before installing it. This concerns where a type is
defined in .NET. The generator still reads the same window message shapes and the page uses the
same [display vocabulary](88-plugin-displays.md).
