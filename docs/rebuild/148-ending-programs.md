# 148. Programs that end with whoever started them

A person stops a task, closes the desktop or loses it to a crash. Nothing it started should go on running, and nobody should
have to wait and guess before the folder it worked in can be deleted. This serves goals 7 and 8 in [the purpose](../purpose.md).

`Daoris.Hal.Windows.Processes` does that for any .NET program on Windows. It needs [the contract](../../src/Core/Daoris.Hal/Processes.cs)
and nothing else. It used to be inside `Daoris.Hal.Windows`, so a host that only starts programs also carried a Git library
and the search for Linux distributions, and the code for Windows' jobs also kept the books for Linux.

## Who does what

| Part | Holds |
| --- | --- |
| [Daoris.Hal](../../src/Core/Daoris.Hal/Group.cs) | The contract, the one `Group` every system's groups are, and how long a program is given to end by itself |
| [Daoris.Hal.Windows.Processes](../../src/Packages/Daoris.Hal.Windows.Processes/SystemProcesses.cs) | Finding a program, its command line and environment, its pipes, the job around it and all it starts, the ask to stop, and the proof that they are gone |
| [WslProcesses](../../src/Packages/Daoris.Hal.Wsl/WslProcesses.cs) in Daoris.Hal.Wsl | Starts at a [site](102-execution.md) over any system's processes, and the end of what they leave in the distribution |
| [WindowsPlatform](../../src/Daoris.Hal.Windows/WindowsPlatform.cs) | Puts the two together with files, load and Git |
| [Table](../../src/Daoris.Hal.Service/Table.cs) in Hal's service | Whose a program is, and ending it when that one ends |

Every program of the product starts through these. Two starts are left out on purpose. A link opens in the person's own browser,
which is theirs to close. The offline `daoris check` asks Git for the tracked files on any system and waits for the answer.

## What each end promises

| The caller has | What is true then |
| --- | --- |
| `Exited` | The program itself ended, with this code. What it started is being ended |
| The tree disposed | Nothing Windows held of it runs, and its files are free |
| The group disposed | The same for every program started in it, and for what they left at a site |
| Nothing, because the host died | Windows ends every program as the host's handles close. At a site that has been read, the shell above the program ends the rest |

An end takes at most ten seconds and then fails instead of claiming success. The next disposal tries again. Disposing one tree at a
site begins the search for what it left there and does not wait for it. Start it in a group to wait.

The second line did not hold before. A disposed tree waited for its program alone. In 25 of 25 runs where a program had ended by itself,
its three children still ran and held their files as the disposal returned. Where the caller ended it, one still ran in 3 of 25.
Now the job is asked whom it holds just before it is ended, and the disposal waits for each of them and then for an empty count.
A process leaves the count [a moment before it lets go](47-run-settlement.md), so the count alone would not do. Both cases are now
0 of 25. A disposal takes about 6 ms, and Hal does it after its answer.

## Use it in another program

```csharp
var processes = new SystemProcesses();
if (processes.Enter(args) is { } code) return code;   // first: this same program is started again for a moment to pass on an ask

var environment = new Dictionary<string, string>(processes.RequiredEnvironment) { ["PATH"] = Environment.GetEnvironmentVariable("PATH")! };
await using var group = processes.OpenGroup();
if (group.Start(new("git", ["--version"], environment, new WindowsPaths().FromSystem(folder))) is not StartResult.Started { Tree: var tree })
    return 1;                                         // NotStarted says why
await using var _ = tree;
await tree.Input.DisposeAsync();
var (output, error) = (new StreamReader(tree.Output).ReadToEndAsync(ct), new StreamReader(tree.Error).ReadToEndAsync(ct));
await Task.WhenAll(output, error);                    // both, or a full pipe holds the program up
var end = await tree.Exited.WaitAsync(ct);
```

Cancelling `ct` leaves the block, and the disposals end the program and all it started. To let it finish first, call
`new Grace(afterInput, afterAsk).GiveAsync(tree, TimeProvider.System)` before. The program gets exactly the environment given.
Several programs that belong together share a group.

A program made for windows has no console to hear an ask on, and a batch file would go on to its next line, so `RequestStop` answers
false for both and nobody waits. What a program has a Windows service start for it is no part of its tree.

A host that already has its own way to start programs can put `WslProcesses` over it. One that wants files, watches and repositories
too takes `Daoris.Hal.Windows`, which brings all of these. [Build the packages](140-packages.md).

```sh
dotnet test tests/Packages/Daoris.Hal.Windows.Processes.Tests
dotnet test tests/Packages/Daoris.Hal.Wsl.Tests
node tools/packages.ts 0.1.0-local.1 _fixtures/packages Daoris.Hal.Windows.Processes
```

The first starts real programs of its own on Windows. The second uses stand-ins.
