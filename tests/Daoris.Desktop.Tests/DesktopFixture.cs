using System.Diagnostics;
using Daoris.Configuration;
using Daoris.Host;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Testing;
using Xunit;

namespace Daoris.Desktop.Tests;

public abstract class DesktopFixture : Host.Tests.WindowFixture, IDisposable
{
    protected readonly Home home;
    protected readonly Machine machine = new();
    protected HostWindow window = null!;

    protected static string Root()
    {
        var at = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(at, "Daoris.Rebuild.slnx"))) at = Path.GetDirectoryName(at)!;
        return at;
    }

    protected DesktopFixture() : base(40, "/work/garden") => home = machine.Profile(Directory.CreateDirectory(
        Path.Combine(Root(), "_fixtures", $"desktop-{Guid.NewGuid():N}")).FullName);

    protected sealed class Machine
    {
        public readonly MemoryFiles Files = new();
        public readonly FakeProcesses Programs;

        public Machine() => Programs = new(Files);

        public Home Profile(string? folder = null) => Home.Resolve(new Hal.Windows.WindowsPlatform
            { Files = Files, Processes = Programs, Load = new FakeLoad(Files, Programs.Clock) }, folder);

        public HostRuntime Host(Home profile) =>
            HostRuntime.Create(profile, Drivers.Installed.Models(Programs.Clock), Programs.Clock);
    }

    protected async Task Visit(Func<Task> visit, Action<CancellationToken>? starting = null)
    {
        var ready = new TaskCompletionSource<HostWindow>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var quit = CancellationTokenSource.CreateLinkedTokenSource(bound.Token);
        starting?.Invoke(quit.Token);
        var running = machine.Host(home).RunAsync(Daoris.Configuration.PressSeat.Desktop, w => ready.SetResult(w), e => throw e, quit.Token);
        try
        {
            window = await ready.Task.WaitAsync(bound.Token);
            await window.Ready.WaitAsync(bound.Token);
            await visit();
        }
        finally
        {
            quit.Cancel();
            await running.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal(0, machine.Programs.Alive);
        }
    }

    protected async Task Seed()
    {
        using var store = new SqliteStore(Path.Combine(home.Folder, "record.db"));
        await using var kernel = Microkernel.Open(store, new FakeClock(), Host.Wiring.Core.Charter, FakeClock.Retry, FakeClock.Lease);
        var writer = kernel.Attach(kernel.Members[2]);
        SessionFact[] facts = [
            new SessionFact.Requested("7", "builder", new(), "/work/garden", "Plant bulbs", null),
            new SessionFact.Entered("7", new(1, Entry.Brief, "Plant bulbs")),
            new SessionFact.RunOpened("7", 1, new("orchard"), null, Opening.Cold, Seeding.Native, [], 100, 0),
            new SessionFact.RunClosed("7", 1, "done", RunCause.Runtime),
            new SessionFact.Became("7", SessionState.Done),
        ];
        foreach (var fact in facts) await writer.SendAdmittedAsync(fact.ToMessage()).WaitAsync(bound.Token);
    }

    protected Process Start(string command, params string[] args)
    {
        var start = new ProcessStartInfo(command) { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true };
        start.Environment["DAORIS_HOME"] = home.Folder;
        start.Environment["DOTNET_ENVIRONMENT"] = "Production";
        foreach (var arg in args) start.ArgumentList.Add(arg);
        return Process.Start(start)!;
    }

    protected async Task Passed(Process process)
    {
        try
        {
            var output = await process.StandardOutput.ReadToEndAsync(bound.Token);
            await process.WaitForExitAsync(bound.Token);
            Assert.True(process.ExitCode == 0, $"Child exited with {process.ExitCode}. {output}");
        }
        finally { await End(process); }
    }

    protected static async Task End(Process process)
    {
        if (process.HasExited) return;
        process.Kill(entireProcessTree: true);
        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
    }

    public void Dispose()
    {
        bound.Dispose();
        Directory.Delete(home.Folder, recursive: true);
    }
}
