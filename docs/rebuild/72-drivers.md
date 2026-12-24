# 72. The driver boundary

[Goal 4](../purpose.md) lets a team work with another maker. A provider's
protocol may change without changing how agents cooperate. A different system
may change how to run a program without changing how a session resumes.

## Follow one request

The console or window opens a home. The installed platform supplies paths,
folder comparison, instance identity, a file hold and the program environment.
The lock covers the interval when the record itself is closed. After startup
the [Hal service](38-hal-service.md) holds the files, processes and load ports.
The platform implementation knows nothing about roles.

The [kernel](36-microkernel.md) records messages and judges permissions.
Consumers read the [bus](40-bus.md). Configuration supplies roles and accounts.
The [runtime](41-runtime.md) owns one session history across attempts.
It indexes the drivers by their cards, opens a run and records what actually
ran. A driver translates its provider's tools, reports and controls. Each driver
uses `RunDoor.Propose` to pass the words and selected file paths of a
`hand_back` separately. Neither a permission card nor a later reader has
to guess where a list of attachments starts in the author's prose.

## Where a change goes

- The [shared Host](../../src/Daoris.Host/Daoris.Host.csproj) builds as a
  library. Its constructor already accepted drivers. Both production seats
  now use that path.
- [Installed.props](../../src/Daoris.Drivers/Installed.props) selects projects.
  [Installed.cs](../../src/Daoris.Drivers/Installed.cs) connects them. A new
  provider implements the existing IDriver and card contract and joins that
  wiring. There is no provider switch in the services or page.
- A program that speaks ACP needs no driver of its own. A person
  [describes it](120-acp-programs.md) in a folder and adds that as an extension.
- A new system implements [IPlatform](../../src/Core/Daoris.Hal/Platform.cs)
  beside [Windows](../../src/Daoris.Hal.Windows/WindowsPlatform.cs). Only
  Windows ships today. The native window still uses Shenora.Windows.
- A program can run in another [site](102-execution.md) on the same computer.
  The account names it. The platform's [process port](../../src/Core/Daoris.Hal/Sites.cs)
  lists sites, maps paths and supplies the command for reaching a local listener.
  WSL registration, shell selection and process cleanup live in the Windows HAL.
  The driver knows how to start its own sign-in and recognise the result.
  [The accounts package](145-accounts.md) keeps each sign-in and its readings, for this host or another.
- Run `dotnet run --project src/Daoris.Drivers -- serve --seat console`.
  The desktop uses the same registration in process.
- The development recorder compiles probes from each driver's `Capture/`
  and an open watch from Hal. Its help and options come from the probes.
  Only referenced projects contribute probes. Product assemblies exclude them. The build plan and the reference
  check share one reader for direct imports in project files.

## Evidence

On first use the starter roles rank the configured choices, including an
[accountless driver](73-ports.md), then consider the other ready makers unless the default cast is fixed on an account.
Each candidate goes through the same profile resolution as a session, including the account's model list. Its driver's
card must be able to carry the role. A checking role prefers a different provider from the one it checks, among those
that can read without writing. [Note 56 G](56-sustained-use.md#g-starter-roles-piece-5) says who takes over.
A person's existing roles stay theirs.
Tests cover three providers, one ready provider and none. Switching provider
in the editor clears that entry's previous account, model and effort.

The Host dependency manifest contains no concrete provider or Windows
implementation. The desktop carries the installed providers and the
system implementation. Registration now uses the platform's folder
comparison just like session ownership. The case-sensitive test system
accepted both `next` and `NEXT`. Work uses the same comparison when opening a task or taking a registration reply. The new console reopened the
[notice](71-relay.md) with the same four results. This was record replay.
The person's run at the window remains open in the roadmap.
