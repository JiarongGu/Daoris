using System.Collections.Concurrent;
using System.Text;
using Daoris.Testing;
using Xunit;

namespace Daoris.Hal.Wsl.Tests;

/// <summary>The end of a start at a site over any system's processes, with a stand-in for `wsl.exe`. No distribution is touched and no program started.</summary>
public sealed class WslProcessesTests
{
    const string Garden = "wsl:1";
    static readonly TimeSpan Bound = TimeSpan.FromSeconds(20);
    static readonly Dictionary<string, string> None = [];

    readonly ConcurrentQueue<string> asked = new();
    readonly TaskCompletionSource<int> program = new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly TaskCompletionSource heard = new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly WslProcesses processes;
    int looks;
    Func<int> look = () => 0;

    public WslProcessesTests()
    {
        var files = new MemoryFiles();
        files.CreateFolder(WslSites.SystemFolder);
        var windows = new FakeProcesses(files) { Clock = TimeProvider.System };
        windows.Register("notes", (_, _) => Task.FromResult(3));
        windows.Register("wsl.exe", async (io, killed) =>
        {
            if (io.Arguments[0] == "--list")
            {
                asked.Enqueue("whether it runs");
                await io.Output.WriteAsync(Encoding.UTF8.GetBytes("Garden\n"), killed);
                return 0;
            }
            if (io.Arguments[^1] is not ("KILL" or "TERM")) return await program.Task.WaitAsync(killed);
            asked.Enqueue(io.Arguments[^1]);
            if (io.Arguments[^1] == "TERM")
            {
                heard.SetResult();   // a second ask would fail here
                return 0;
            }
            Interlocked.Increment(ref looks);
            return look();
        });
        processes = new(windows, new(windows.Start, TimeProvider.System, "wsl.exe", () => [new(Garden, "Garden")], () => []), TimeProvider.System);
    }

    static ITree Tree(StartResult result) => Assert.IsType<StartResult.Started>(result).Tree;
    static StartSpec Codex => new("codex", [], None, FilePath.Parse("/people/me/work")) { Site = Garden };

    [Fact]
    public async Task A_start_that_names_no_site_is_the_systems_own()
    {
        await using var group = processes.OpenGroup();
        foreach (var start in new Func<StartSpec, StartResult>[] { processes.Start, group.Start })
        {
            await using var tree = Tree(start(new("notes", [], None, WslSites.SystemFolder)));
            Assert.Equal(new Exit(ExitKind.Finished, 3), await tree.Exited.WaitAsync(Bound));
        }
        await group.DisposeAsync().AsTask().WaitAsync(Bound);
        Assert.Empty(asked);
    }

    [Fact]
    public async Task A_group_is_over_only_once_what_its_start_left_there_is_and_a_failed_end_is_tried_again()
    {
        var group = processes.OpenGroup();
        await using var tree = Tree(group.Start(Codex));
        look = () => 1;
        await Assert.ThrowsAsync<IOException>(() => group.DisposeAsync().AsTask().WaitAsync(Bound));
        Assert.Equal(ExitKind.Killed, (await tree.Exited.WaitAsync(Bound)).Kind);
        Assert.Equal(StartFailure.GroupEnded, Assert.IsType<StartResult.NotStarted>(group.Start(Codex)).Why);

        look = () => 0;
        await group.DisposeAsync().AsTask().WaitAsync(Bound);
        await group.DisposeAsync().AsTask().WaitAsync(Bound);
        Assert.Equal(2, looks);
    }

    /// <summary>Nobody read this site, so no shell stayed above the program to look and Daoris does: once, for the program's end and the group's together.</summary>
    [Fact]
    public async Task What_a_program_left_as_it_ended_is_looked_for_once_whoever_ends_after_it()
    {
        await using var group = processes.OpenGroup();
        Assert.False(group.Measure().Partial);
        await using var tree = Tree(group.Start(Codex));
        Assert.True(group.Measure().Partial);   // what it uses there is in no reading of Windows
        program.SetResult(0);
        Assert.Equal(new Exit(ExitKind.Finished, 0), await tree.Exited.WaitAsync(Bound));
        await tree.DisposeAsync();
        await group.DisposeAsync().AsTask().WaitAsync(Bound);
        Assert.Equal(["whether it runs", "KILL"], asked);
    }

    [Fact]
    public async Task An_ask_goes_to_the_programs_there_once_and_their_end_is_told_as_stopped()
    {
        await using var tree = Tree(processes.Start(Codex));
        Assert.True(tree.RequestStop());
        await heard.Task.WaitAsync(Bound);
        Assert.True(tree.RequestStop());
        program.SetResult(143);
        Assert.Equal(new Exit(ExitKind.Stopped, 143), await tree.Exited.WaitAsync(Bound));
        Assert.False(tree.RequestStop());
        Assert.Equal("TERM", Assert.Single(asked, word => word == "TERM"));
    }

    [Fact]
    public async Task What_the_site_cannot_carry_never_starts_alone_or_in_a_group()
    {
        await using var group = processes.OpenGroup();
        foreach (var start in new Func<StartSpec, StartResult>[] { processes.Start, group.Start })
        {
            Assert.Equal(StartFailure.NotFound, Assert.IsType<StartResult.NotStarted>(start(Codex with { Site = "wsl:2" })).Why);
            Assert.Equal(StartFailure.Unrepresentable, Assert.IsType<StartResult.NotStarted>(start(Codex with { Arguments = ["a\0b"] })).Why);
        }
        Assert.Empty(asked);
    }
}
