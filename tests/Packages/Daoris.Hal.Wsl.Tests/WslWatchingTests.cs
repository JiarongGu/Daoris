using System.Text;
using Daoris.Testing;
using Xunit;

namespace Daoris.Hal.Wsl.Tests;

/// <summary>What a watch of a distribution's own files makes of the program that watches there, with a stand-in for that program.</summary>
public sealed class WslWatchingTests
{
    static readonly TimeSpan Bound = TimeSpan.FromSeconds(20);
    static readonly Site Garden = new(FakeSites.Garden, "Garden");
    static readonly FilePath Folder = FilePath.Parse("//wsl.localhost/Garden/people/me/work");

    static Task Say(ProgramIo io, string text) => io.Output.WriteAsync(Encoding.UTF8.GetBytes(text)).AsTask();

    static IWatch Watch(FakeProgram program)
    {
        var programs = new FakeProcesses(new MemoryFiles()) { Sites = new FakeSites() };
        programs.Register("python3", program);
        return WslSites.Watch(programs.Start, Garden, FilePath.Parse("/people/me/work"), Folder, 100, TimeProvider.System);
    }

    [Theory]
    [InlineData("//wsl.localhost/Garden/people/me", "/people/me")]
    [InlineData("//WSL$/garden/a\uF03Ab", "/a:b")]
    [InlineData("//wsl.localhost/Garden", "/")]
    [InlineData("//wsl.localhost/Other/home", null)]
    [InlineData("//server/Garden/home", null)]
    [InlineData("D:/Garden", null)]
    public void A_folder_a_registered_distribution_serves_is_known_by_its_place_there(string folder, string? there) =>
        Assert.Equal(there, WslSites.Served(FilePath.Parse(folder), () => [Garden])?.There.Text);

    [Fact]
    public async Task What_the_program_tells_is_told_under_the_folder_given_and_letting_go_closes_its_input()
    {
        var (taken, left) = (new TaskCompletionSource(), new TaskCompletionSource<string>());
        var watch = Watch(async (io, _) =>
        {
            await Say(io, "ready\0Ta/b:c\0A新\0Tcut");
            await Say(io, " here\0");
            await taken.Task;
            await Say(io, "L\0");
            Assert.Equal(0, await io.Input.ReadAsync(new byte[1]));
            left.SetResult(io.Arguments[^1]);
            return 0;
        });
        await watch.Ready.WaitAsync(Bound);
        Change[] wanted = [new Change.Touched(Folder / "a/b\uF03Ac"), new Change.Rescan(Folder / "新"), new Change.Touched(Folder / "cut here"), new Change.Rescan(Folder)];
        foreach (var change in wanted)
        {
            if (change == wanted[^1]) taken.SetResult();   // a loss would replace what still waits
            Assert.Equal(change, await watch.Changes.ReadAsync().AsTask().WaitAsync(Bound));
        }
        Assert.False(left.Task.IsCompleted);
        await watch.DisposeAsync().AsTask().WaitAsync(Bound);
        Assert.Equal("/people/me/work", await left.Task.WaitAsync(Bound));
    }

    [Fact]
    public async Task An_end_the_program_tells_or_comes_to_is_the_watchs_end()
    {
        async Task<FileFault> End(FakeProgram program)
        {
            await using var watch = Watch(program);
            return Assert.IsType<Change.Ended>(await watch.Changes.ReadAsync().AsTask().WaitAsync(Bound)).Why;
        }
        var gone = await End(async (io, _) => { await Say(io, "ready\0ENotFound it is gone\0"); return 0; });
        Assert.Equal((FileFaultKind.NotFound, Folder), (gone.Kind, gone.Path));
        var died = await End(async (io, _) => { await Say(io, "ready\0"); await io.Error.WriteAsync("The garden closed."u8.ToArray()); return 1; });
        Assert.Equal(FileFaultKind.Other, died.Kind);
        Assert.Contains("The garden closed.", died.Message);
    }

    [Fact]
    public async Task A_distribution_that_does_not_answer_keeps_no_one_waiting_for_the_watch()
    {
        var never = new TaskCompletionSource<int>();
        var watch = await Task.Run(() => Watch((_, killed) => never.Task.WaitAsync(killed))).WaitAsync(Bound);
        Assert.False(watch.Ready.IsCompleted);
        await watch.DisposeAsync().AsTask().WaitAsync(Bound);
    }

    [Fact]
    public async Task A_program_that_cannot_watch_is_told_as_the_watch_never_being_ready_and_as_its_end()
    {
        async Task<FileFault> Refused(FakeProgram program)
        {
            await using var watch = Watch(program);
            var refused = await Assert.ThrowsAsync<FileFault>(() => watch.Ready.WaitAsync(Bound));
            Assert.Same(refused, Assert.IsType<Change.Ended>(await watch.Changes.ReadAsync().AsTask().WaitAsync(Bound)).Why);
            return refused;
        }
        Assert.Equal(FileFaultKind.Denied, (await Refused(async (io, _) => { await Say(io, "EDenied it is closed\0"); return 0; })).Kind);
        Assert.Contains("python3", (await Refused((_, _) => Task.FromResult(127))).Message);
        Assert.Contains("No such garden", (await Refused(async (io, _) => { await Say(io, "No such garden"); return 1; })).Message);
    }
}
