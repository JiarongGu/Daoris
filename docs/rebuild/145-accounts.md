# 145. The accounts a host holds

A person has a subscription with one maker, two with another, and a program on the computer that needs no sign-in.
Before any agent works, somebody has to know where each sign-in lives, open the page to sign in, ask what the account
offers and see how much is left of it. This serves goals 4, 8 and 11 in [the purpose](../purpose.md).

`Daoris.Accounts` does that for any program that can start a process. It needs [the driver contract](140-packages.md)
and no kernel, record, settings file or scheduler. These used to be inside the Runtime, so another host had to
bring sessions, admission and SQLite along to ask whether an account is signed in.

## Who does what

| Part | Holds |
| --- | --- |
| A driver's [AccountAccess](../../src/Daoris.Runtime.Protocol/AccountProcess.cs) | The provider's commands and words: the variable of its home, how to sign in, and how to read the identity, the models and the allowance |
| [AccountBook](../../src/Packages/Daoris.Accounts/AccountBook.cs) | Each account's environment and home, the one check or sign-in at work on it, its deadline, cancelling, and what was last read |
| [UsageReadings](../../src/Packages/Daoris.Accounts/UsageReadings.cs) | The allowance of each account as checks and runs reported it, in order of time |
| [UsageLedger](../../src/Packages/Daoris.Accounts/UsageLedger.cs) | [What the turns used](#what-the-turns-used), by day, login, repository, role and model |
| The host, by [IAccountHost](../../src/Packages/Daoris.Accounts/AccountHost.cs) | Starting and ending programs, the environment they start with, and the other systems on the computer |
| [ProviderAccounts](../../src/Daoris.Runtime/ProviderAccounts.cs) in Runtime | Which account a role may use, by the settings of its place and what the book has read |
| [AccountPrograms](../../src/Daoris.Runtime/AccountPrograms.cs) in Runtime | Daoris as the host: every program admitted, started through Hal and ended with its group |

A new provider brings an `AccountAccess` and changes nothing here. A new host brings an `IAccountHost`. The kernel carries
`account.usage` and the turn's end as facts of any provider, and knows nothing of signing in.

## Use it in another host

Reference `Daoris.Accounts` and the drivers you want. With `Daoris.Hal.Windows` a host is this much:

```csharp
sealed class Machine(IPlatform platform, string folder) : IAccountHost
{
    public StringComparer VariableNames => StringComparer.FromComparison(platform.Processes.VariableNames);
    public string Folder => folder;
    public Task<ProgramEnvironment> EnvironmentAsync(CancellationToken ct) =>
        Task.FromResult(new ProgramEnvironment(new ProgramEnvironment(platform.ProgramEnvironment, platform.Processes.VariableNames)
            .Start(platform.Processes.RequiredEnvironment), platform.Processes.VariableNames));

    public async Task<T> RunAsync<T>(AccountStart start, Func<ProgramStreams, Func<Task<double?>>, CancellationToken, Task<T>> exchange, CancellationToken ct)
    {
        await using var group = platform.Processes.OpenGroup();
        var result = group.Start(new(start.Command[0], start.Command[1..], start.Environment, platform.Paths.FromSystem(start.Folder)));
        if (result is not StartResult.Started { Tree: var tree })
            throw new HalFault(result is StartResult.NotStarted { Why: StartFailure.NotFound } ? Fault.NotFound : Fault.Other, start.Command[0]);
        using var streams = new ProgramStreams(tree.Input, tree.Output, tree.Error, () => { });
        return await exchange(streams, async () => await tree.Exited.WaitAsync(ct) is { Kind: ExitKind.Finished, Code: var code } ? code : null, ct);
    }
}

await using var book = new AccountBook(drivers.ToDictionary(d => d.Describe().Provider, d => (d, d.Describe())),
    new Machine(platform, folder), TimeProvider.System, readings => Show(readings), closing);
book.Configure([("codex", new Account("day", ImmutableSortedDictionary<string, string>.Empty.Add("CODEX_HOME", home), true))]);
book.Press("login", Guid.NewGuid().ToString(), "codex", "day", null);
```

`Press` answers at once and the readings follow. `inspect` checks every account nobody has read. `login` and `refresh`
name an account, with the method `code` to sign in by a code. `cancel` and `return` also name the operation they mean, so a
late press never ends the next attempt. A `login` that names a waiting one replaces it, and any `login` goes before a check
([201](201-signing-in-another-account.md#the-rules-underneath)). A key counts once. A problem is a key of `AccountProblem`, for the host's own words.

Give the book a `PersonPrograms` as its `Person` and an account can leave out more than its site: its home is then the
provider's usual one under the person's folder. `AccountStart.Home` names the folder to make first in that case. Without a
`Person`, an account here needs its home written down. The rest of what its programs find is `EnvironmentAsync`'s answer, asked at
each start, and what the account sets goes over it.

```csharp
book.Person = new(new ProgramEnvironment(platform.ProgramEnvironment, platform.Processes.VariableNames).Profile is { } profile
    ? platform.Paths.Portable(profile) : null);
```

Its `Separate` is a folder the host keeps for sign-ins apart from the person's own. The readings give each provider's part of it
as `Homes`, where a window can put [another account](201-signing-in-another-account.md). Homes there are made when first needed.

A host with no other system leaves out `SitesAsync` and `SiteAsync`. One that has them can sign in [there](102-execution.md),
and gives its environment a `LoopbackGet` if a page's last address has to be handed over.

## What holds in every host

- One account has one operation at a time. Changing its environment or removing it ends that operation.
  Disposing the book also stops site discovery and any last identity check, even if the host stays open.
- A sign-in has ten minutes and a check one. Reading a site first is no part of that.
- When the provider has taken a sign-in and the reading after it is cut short, the identity is asked for once more, for up
  to 15 seconds, and never the sign-in. The account then says what is missing and is not ready until a refresh.
- An account whose program or site is not there is not ready. A later `inspect` looks for it again. `Look` with a key, which a
  host may call after every reading, does not.
- A place can give an account another home. It is read apart under the same name and says so (`Apart`).
- The credentials stay with the provider's program. Nothing it printed is shown, except the page and the code it asks for.
  What the page gave the person to hand back goes to the program's input and is kept nowhere.
  A check that failed says only that. While writing a host, log what its `RunAsync` throws.
- An account's fingerprint is on record with every run, so [its form is fixed](../../tests/Packages/Daoris.Accounts.Tests/AccountBookTests.cs).

## An allowance shown and an allowance decided

The readings of a check and of a run meet in `UsageReadings`, by the account's fingerprint. The later one of a window
stands. The window shows an account as limited while a window says that it blocks or the last turn ended at the limit.

Runtime decides separately who takes the work. It counts only [a turn that ended at the limit](44-limits.md), by its place in the record,
so that a restart decides the same. A warning about an allowance excludes nobody. Both use `AccountScope` for whose
allowance it is. These are two questions, so neither is computed from the other.

## What the turns used

A provider reports a turn's tokens while it runs, each report in place of the one before. A host that adds them all counts a turn several
times. `UsageLedger` counts it once, when it ends:

```csharp
var ledger = new UsageLedger();
ledger.Report(session, run, turn, usage, at);                                 // Report.Usage from the driver
var key = ledger.Ended(session, run, turn, at, new(login, repository, role, model), account);
var day = ledger.Days[key];                                                   // the sums, and every turn behind them
```

- `login` is an `AccountScope`, so a home with a new name goes on with its total and another login under the old name starts its own.
- A turn nobody reported on counts as a turn, and its tokens stay unknown. Zero is what a provider said was zero.
- An amount of money stays with its turn. Providers count it over different spans, so it is not added up.

The window draws these days as rows. What the work cost the computer is [another figure](176-sharing-a-machine.md#tokens-are-counted-apart).
