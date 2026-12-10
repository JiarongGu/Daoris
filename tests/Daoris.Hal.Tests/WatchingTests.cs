using Xunit;

namespace Daoris.Hal.Tests;

/// <summary>The watch every implementation shares, fed directly as a system would feed it.</summary>
public sealed class WatchingTests
{
    static readonly FilePath Folder = FilePath.Parse("C:/w");

    static List<Change> Taken(IWatch watch)
    {
        var taken = new List<Change>();
        while (watch.Changes.TryRead(out var change)) taken.Add(change);
        return taken;
    }

    [Fact]
    public void Changes_past_the_bound_untaken_are_one_rescan_of_the_folder_and_a_change_after_it_is_told()
    {
        var watch = new Watching(Folder, most: 2);
        foreach (var name in new[] { "a", "b", "c", "d" }) watch.Touched(Folder / name);
        Assert.Equal([new Change.Rescan(Folder)], Taken(watch));
        watch.Touched(Folder / "e");
        Assert.Equal([new Change.Touched(Folder / "e")], Taken(watch));
    }

    [Fact]
    public void A_whole_write_s_temp_is_never_told_a_file_s_or_a_folder_s()
    {
        var watch = new Watching(Folder, most: 10);
        var temp = Folder / TempNames.For("a.txt");
        watch.Touched(temp);
        watch.Appeared(temp);
        Assert.Empty(Taken(watch));
    }

    [Fact]
    public async Task The_end_is_told_last_once_what_the_system_holds_is_let_go_of_and_a_disposal_waits_for_it()
    {
        var watch = new Watching(Folder, most: 10);
        var held = new Held(watch);
        watch.Hold(held);
        watch.End(new FileFault(FileFaultKind.NotFound, Folder, "gone"));
        watch.Touched(Folder / "late");   // after the end: not told
        await watch.DisposeAsync();
        Assert.True(held.LetGo);
        var ended = Assert.IsType<Change.Ended>(Assert.Single(Taken(watch)));
        Assert.Equal(FileFaultKind.NotFound, ended.Why.Kind);
        Assert.True(watch.Changes.Completion.IsCompleted);
    }

    /// <summary>A system's hold that sees, as it is let go of, whether the end was told already.</summary>
    sealed class Held(Watching watch) : IDisposable
    {
        public bool LetGo { get; private set; }

        public void Dispose()
        {
            Assert.Equal(0, watch.Changes.Count);   // the reader hears of the end only once this is let go of
            LetGo = true;
        }
    }
}
