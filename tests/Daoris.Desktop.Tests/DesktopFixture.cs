using System.Diagnostics;
using Daoris.Configuration;
using Daoris.Host;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Testing;
using Xunit;

namespace Daoris.Desktop.Tests;

public abstract class DesktopFixture : IDisposable
{
    protected readonly CancellationTokenSource bound = new(TimeSpan.FromSeconds(40));
    protected readonly Home home;

    protected static string Root()
    {
        var at = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(at, "Daoris.Rebuild.slnx"))) at = Path.GetDirectoryName(at)!;
        return at;
    }

    protected DesktopFixture() => home = Home.Resolve(Directory.CreateDirectory(
        Path.Combine(Root(), "_fixtures", $"desktop-{Guid.NewGuid():N}")).FullName);

    protected static HostRuntime Fake(Home home, CodexServer? server = null)
    {
        var files = server?.Files ?? new MemoryFiles();
        var programs = server?.Processes ?? new FakeProcesses(files);
        return Program.CreateHost(home, files, programs, new FakeLoad(files, programs.Clock), programs.Clock);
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
