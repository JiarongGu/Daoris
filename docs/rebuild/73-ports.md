# 73. A third driver at work

[Goals 1, 3, 4 and 10](../purpose.md) meet when another maker can take
a reading of ordinary work. [D57](../decisions/D57.md) put the choice of
drivers in one place. [D58](../decisions/D58.md) asks what still has to
change inside Daoris when the next driver works differently.

## Follow the work

One window test gives the host three drivers and asks for a reading-club
notice. The first two serve the same model family. The first takes plain
text. The last takes native entries and has no sign-in, program or home
directory requirement. The real configuration, kernel, runtime, work service
and views carry the request and the draft. The agents are scripted.
The third reads it and the record credits its actual provider and model.
The second never opens. The existing family choice already did this job.

The kernel records messages and checks permissions. The bus delivers them.
Configuration resolves a role, its settings and any account it names.
Runtime owns the conversation, handover, attempts, usage and evidence.
A model driver supplies its card, translates its provider's operations and
reports what ran. Views present recorded facts. Work may involve a project
with Git, but the notice uses neither a repository nor a check command.

## Adding a model driver

- For a program that speaks ACP, [describe it](120-acp-programs.md) instead.
- Implement [IDriver](../../src/Daoris.Runtime.Protocol/Driver.cs) and wire it at
  [installation](72-drivers.md). Give models their family where several
  providers serve it. Describe the accepted model names, seed form, launch
  variables, permissions and run capabilities on the card.
- A driver can use the configured environment directly. No sign-in means
  no inspection, refresh or login. A named account can still be disabled,
  selected, pinned or limited. An explicitly chosen driver that needs no
  account can fill starter roles. An empty account list still means the
  person has made none eligible.
- For discovery or login supply [AccountAccess](../../src/Daoris.Runtime.Protocol/AccountProcess.cs).
  A driver that stores login state in a directory names its variable. A driver
  without that variable can read the resolved account environment. An absent
  driver, a missing directory and a driver with no sign-in have separate
  meanings. The editor combines the card and discovered names, and explains
  availability using the same account choices as a run. Say where the login lives
  by default at a [site](102-execution.md) if the program can run at one.
- Carry private resume details in the driver's mark. For instance Codex reads
  its effective Windows sandbox level from the same mark in its probe and on
  resume. The shared opening carries the mark, tree and seed confirmation.

## Adding a system

[Hal](37-platform.md) supplies one platform at boot. The host resolves one
home and uses that platform's files, processes and load throughout restart.
The native desktop owns its browser storage and window layout. The discarded
five-directory scheme had only test callers and disagreed with both seats.

A tool path enters the record once, on the system that ran the action.
The activity row and output index read that spelling even on replay. On
a case-sensitive system `/work/draft\notes` becomes `draft\notes` under
`/work`, while `/WORK/other` stays absolute. Windows recognises a verbatim
name and folds case at a folder boundary. A provider's own configuration
reply follows the platform reported by that provider.

The system also says how to compare environment names. That choice is
independent of file names. [ProgramEnvironment](../../src/Daoris.Hal.Calls/ProgramEnvironment.cs)
combines the layers for each start. Which variables to pass belongs to the
caller. A declared program gets the person's program environment, a session
gets [the same](211-programs-as-in-direct-use.md) with its attempt's settings and the driver's adjustments over it, and Copies uses
its own Git settings. A delivery command keeps the person's program environment. A case-sensitive platform can keep both `Path`
and `PATH`. The editor uses the variables declared by the driver and follows the
same ordinal key order for aliases as the settings reader. The history
shows the winning spelling across scopes, including a later removal.
Preview, directory listing and checkout use the same path separators.
A host test opens the actual file in the index, and the Git fixture
checks a worktree whose parent contains a literal backslash.

These were extension tests with two model drivers installed. [Grok](74-grok.md)
then joined the installation on the Windows platform. The person's [window run](../../ROADMAP.md)
remains open.
