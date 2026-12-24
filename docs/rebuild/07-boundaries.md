# Wave 4a, slice 0: two boundaries corrected before anything builds on them

> **History (2026-12-19).** Two boundaries corrected in wave 4a between units and a kernel port that are no longer in the solution (the reference census it describes is still run by `tools/references-census.ts`). Current truth: [note 36](36-microkernel.md) and [note 00](00-loop-kit.md).

The whole-product pass at M1 (`m1-pass.md`) found two boundaries that would cost more later. Both are refactors: no
behaviour changes, every existing test keeps passing, and the units end smaller or equal.

## 1. Work stands on the kernel alone

Work references Delivery (for `IReviews`) and Copies (for `RepoId`, `Proof`). Authority must not depend on the units it
authorises.

- Shared identities and ports move into `src/Core/Daoris.Kernel` (namespace `Daoris.Kernel`, beside `Outcome` and the rows):
  `RepoId`;
  Delivery's `IReviews` port (a role's holder, whether a landing needs the owner); Sessions' supervisor port.
- Copies, Delivery, Sessions and Work use the kernel's types; Work's project references only the kernel; the composition
  (tests' `Support` today, the Host next) wires Work's implementations into Delivery and Sessions.
- A project reference census: `tools/rebuild-checks.ts` gains a step that reads each new project's references and fails
  on any not in this table (the table lives in `tools/units.json`: each judged unit's `references`, and the top-level
  `testStub` naming the testing project, `Daoris.Testing`, which holds the stub agent and the ports' fakes; a unit that composes the others says `"any"`, and a unit without `references` fails, so a
  field left out never skips a unit and a rename carries its own table):
  Kernel → nothing; Drivers → Kernel; Copies → Kernel; Access → Kernel; Work → Kernel, Access; Delivery → Kernel, Drivers,
  Copies; Sessions → Kernel, Drivers, Copies, Delivery, Work, Access; Map → Kernel, Copies; Plugins, Views → Kernel; Hal → Kernel;
  Doctrine → nothing; Host, Desktop, Page, Tools → any. A test project may also reference what its
  unit references and the stub agent, and, outside the core (`core` in the same file: Kernel, Access, Work), the system layer
  Hal, whose real side its tests run against; a core unit's projects and test projects never reference it. The same census holds one feed: a line of the units' production code that channels or makes a
  row change (`Channel<RowChange>`, `new Upserted(`, `new Removed(`) anywhere but the kernel's `RowFeed` fails, naming its file and line
  (`09-rows.md`).

## 2. One way to ask an agent a question

Delivery's reader (`DeliveryReader`) starts an agent read-only with a deadline and reads a verdict from its last message;
the role-holder runner (next slice) would do the same. One mechanism, in Drivers:

```csharp
public sealed record Inquiry(AgentId Agent, AccountId? Account, string WorkingDirectory, string Prompt, TimeSpan Deadline,
    string? Model = null, string? Effort = null, Func<string, Task>? Started = null);   // Started: told the run's session as it exists
public sealed record InquiryAnswer(Outcome Outcome, string LastMessage, string? Tier, string Raw, string? Session = null);
// The one way in is the kernel port IInquirer (InquiryAsk -> InquiryReply, in kernel words), implemented by Drivers' AgentInquirer: Work's holder runner and Delivery's reader both ask through it.
```

An inquiry (`Inquiries.AskAsync`, reached through `AgentInquirer`) starts in `RunMode.Read`, denies every permission ask, ends the run at the deadline (`TimedOut`), maps a
limit, sign-out or refusal to `Refused`, a crash to `Broken`, and returns the last message as said. It never interprets
the words: Delivery reads `PASS` / `RED` from `LastMessage`; the holder runner reads its own form. Delivery's reader
becomes a thin caller; its tests move to Drivers where they test the mechanism, and stay in Delivery where they test the
verdict.

## Proof

All existing tests pass unchanged in what they assert; the reference census passes and fails on a planted reference
(Work → Delivery) in its own test; Delivery's production shrinks by what moved.
