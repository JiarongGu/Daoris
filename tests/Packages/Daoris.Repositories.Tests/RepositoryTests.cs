using Daoris.Hal;
using Daoris.Hal.Protocol;
using Daoris.Hal.Service;
using Daoris.Kernel;
using Daoris.Testing;
using Xunit;

namespace Daoris.Repositories.Tests;

/// <summary>What the package says of Git without starting one. What only an installed Git can judge is asked of real repositories in Daoris.Copies.Windows.Tests.</summary>
public sealed class RepositoryTests : IDisposable
{
    readonly FakeClock clock = new();
    readonly MemoryFiles files = new();
    readonly CancellationTokenSource bound = new(TimeSpan.FromSeconds(20));
    HalClient hal = null!;
    Handle handle = null!;
    FakeProcesses programs = null!;
    CancellationToken Until => bound.Token;
    DateTimeOffset By => clock.Now + FakeClock.Lease;
    public void Dispose() => bound.Dispose();

    async Task<Microkernel> OpenAsync(FakeProgram? git = null, IRepositories? library = null)
    {
        programs = new FakeProcesses(files) { Sites = new() };
        if (git is not null) programs.Register("git", git);
        var bus = Microkernel.Open(new SqliteStore(":memory:"), clock, new([Attrs.None, Attrs.None], [new(0, Effect.Allow, new("*", []))]), FakeClock.Retry, FakeClock.Lease);
        _ = (await HalService.OpenAsync(bus.Attach(bus.Members[0]), files, programs, null, 2, FakeClock.Lease, clock, Until, library)).RunAsync();
        hal = new(handle = bus.Attach(bus.Members[1]));
        return bus;
    }

    // A shell of Git for Windows rewrites a drive that follows a slash, so only a share is given Git's prefix.
    [Theory]
    [InlineData("/work", "D:/team/work", null, "D:/team/work")]
    [InlineData("/work", "//server/team/work", null, "%(prefix)///server/team/work")]
    [InlineData("/work", null, "/mnt/here", "/mnt/here/work")]
    [InlineData("//hill/people/me/work", null, "", "/people/me/work")]
    [InlineData("/any/*", null, null, null)]
    public async Task A_program_is_told_of_the_folder_it_starts_in_by_the_name_Git_compares_there(string folder, string? resolved, string? site, string? named)
    {
        files.ResolveFolder = path => path.Text == folder && resolved is not null ? FilePath.Parse(resolved) : null;
        files.CreateFolder(FilePath.Parse(folder));
        await using var bus = await OpenAsync();
        var system = new ProgramEnvironment(new Dictionary<string, string>(), StringComparison.Ordinal)
            { Site = site is null ? null : new("hill", "/people/me", [new("//hill", ""), new("", site)]) };
        var given = await GitRoot.ForProgramAsync(hal, system, folder, new Dictionary<string, string> { ["PATH"] = "/tools" }, null, By, Until);
        Assert.Equal("/tools", given["PATH"]);
        Assert.Equal(named, given.GetValueOrDefault("GIT_CONFIG_VALUE_0"));
        // A share shows no executable bit and takes no link, and Git is told that beside the folder.
        Assert.Equal(resolved?.StartsWith("//") == true ? "false" : null, given.GetValueOrDefault("GIT_CONFIG_VALUE_1"));
        Assert.Equal(named is null ? 1 : resolved?.StartsWith("//") == true ? 8 : 4, given.Count);
    }

    [Fact]
    public async Task Files_a_site_keeps_are_read_by_the_Git_there_and_the_references_by_the_one_here()
    {
        const string work = "/hill/people/me/work";
        files.CreateFolder(FilePath.Parse(work));
        await using var bus = await OpenAsync();
        var git = new GitPrograms(new(new(handle, clock, FakeClock.Lease, FakeClock.Retry), async ct =>
        {
            var read = (await handle.ReadAsync(ct))!;
            await handle.Acknowledge(read.Receipt);
            return read.Message.Message;
        }), null, folder => ("include.path", $"{folder}.gitconfig"), nativeSite: root => root.StartsWith("/hill/") ? FakeSites.Garden : null);
        var checkout = new Checkout(git, work);
        Assert.Contains("Hill: Garden keeps these files and has no Git", (await Assert.ThrowsAsync<IOException>(() => git.KeptElsewhereAsync(work, Until))).Message);

        var ran = new List<ProgramIo>();
        programs.Register("git", async (io, _) =>
        {
            ran.Add(io);
            if (io.Arguments.Contains("--get-regexp")) await io.Output.WriteAsync("filter.lfs.clean\ngit-lfs clean -- %f\0"u8.ToArray());
            return 0;
        });
        await checkout.SnapshotAsync($"{work}/.git", Until);
        Assert.All(ran, io => Assert.Equal(FakeSites.Garden, io.Site));
        Assert.Equal(["config", "write-tree", "read-tree", "add", "write-tree"], ran.Select(io => io.Arguments.First(a => a is "config" or "write-tree" or "read-tree" or "add")));
        var add = ran[3];
        Assert.Equal("/people/me/work", add.WorkingFolder.Text);
        Assert.Contains("filter.lfs.clean=git-lfs clean -- %f", add.Arguments);
        Assert.Contains("include.path=/people/me/work.gitconfig", add.Arguments);
        Assert.StartsWith("/people/me/work/.git/daoris-index-", add.Environment["GIT_INDEX_FILE"]);
        Assert.Equal(("/dev/null", "/site/bin"), (add.Environment["GIT_CONFIG_GLOBAL"], add.Environment["PATH"]));

        await new RepositoryChanges(git, work).CreateAsync("refs/heads/a", "abc", Until);
        Assert.Null(ran[^1].Site);
    }

    [Theory]
    [InlineData("1", "2")]
    [InlineData("", "1")]
    [InlineData("many", "many")]
    [InlineData("-1", "-1")]
    public async Task Git_settings_a_program_already_has_stay_and_the_folder_follows_them(string count, string after)
    {
        await using var bus = await OpenAsync();
        var had = new Dictionary<string, string> { ["git_config_count"] = count, ["GIT_CONFIG_KEY_0"] = "user.name", ["GIT_CONFIG_VALUE_0"] = "me" };
        var given = await GitRoot.ForProgramAsync(hal, new(new Dictionary<string, string>(), StringComparison.OrdinalIgnoreCase), "/work", had, null, By, Until);
        Assert.Equal(count, had["git_config_count"]);
        Assert.Equal(after, Assert.Single(given, v => v.Key.Equals("GIT_CONFIG_COUNT", StringComparison.OrdinalIgnoreCase)).Value);
        if (count == "") return; // Git counts none of them, so the first place is free.
        Assert.Equal(("user.name", "me"), (given["GIT_CONFIG_KEY_0"], given["GIT_CONFIG_VALUE_0"]));
        Assert.Equal(after == "2" ? "/work" : null, given.GetValueOrDefault("GIT_CONFIG_VALUE_1"));
    }

    [Theory]
    [InlineData("refs/heads/release/1", false, true)]
    [InlineData("packed-refs", false, true)]
    [InlineData("reftable/tables.list", false, true)] // a reftable repository moves every branch here
    [InlineData("", true, true)]
    [InlineData("refs", true, true)]
    [InlineData("refs/heads/release", true, true)]
    [InlineData("reftable", true, true)]
    [InlineData("refs/heads/side", false, false)]
    [InlineData("refs/heads/rel", true, false)]
    [InlineData("objects/ab", true, false)] // a commit on any branch makes these
    [InlineData("worktrees/copy", true, false)]
    public void Only_what_can_move_the_branch_asks_for_a_look(string path, bool rescan, bool looks) =>
        Assert.Equal(looks, LineWatches.MayMove("release/1", new(path, rescan)));

    // A service with a reader of its own inbox, as Map is.
    CommitReader Reads()
    {
        var reader = new CommitReader(new(handle, clock, FakeClock.Lease, FakeClock.Retry), null);
        _ = Task.Run(async () =>
        {
            while (await handle.ReadAsync() is { } read)
            {
                if (read.Message.Message.Kind == HalProtocol.ProcEnded) reader.Told(read.Message.Message);
                await handle.Acknowledge(read.Receipt);
            }
        });
        return reader;
    }

    [Fact]
    public async Task Another_set_of_lines_leaves_the_rest_alone_and_a_git_folder_put_in_place_is_followed_from_the_next_look()
    {
        foreach (var name in new[] { "one", "two" }) await files.CreateFolderAsync(FilePath.Parse($"/{name}/.git/refs/heads"));
        await files.CreateFolderAsync(FilePath.Parse("/linked"));
        await files.WriteWholeAsync(FilePath.Parse("/linked/.git"), "gitdir: D:\\one\\.git\\worktrees\\linked\n"u8.ToArray(), Until);
        await using var bus = await OpenAsync(async (io, ct) =>
        {
            await io.Output.WriteAsync("tip"u8.ToArray(), ct);
            return 0;
        });
        var reader = Reads();
        async Task<LineMove> Next()
        {
            LineMove move;
            while (!reader.Lines.TryTake(out move)) await reader.Lines.WaitAsync(Until);
            return move;
        }
        Task Commit(string folder) => files.WriteWholeAsync(FilePath.Parse($"{folder}/.git/refs/heads/main"), "tip"u8.ToArray(), Until).AsTask();
        await reader.Lines.Follow([("/one", "main"), ("/two", "main")]).WaitAsync(Until);
        // The one that stays is told of this change through the watch it had: a new one would tell of its own beginning first.
        await reader.Lines.Follow([("/one", "main"), ("/three", "main")]).WaitAsync(Until);
        Assert.Equal(("/three", true), (await Next() is var lost ? lost.Folder : "", lost.Lost is not null));
        await Commit("/two");
        await Commit("/one");
        Assert.Equal(new("/one", "main", null), await Next());

        // As a system does that follows the old folder and says nothing.
        await files.MoveAsync(FilePath.Parse("/one/.git"), FilePath.Parse("/one/old"));
        await files.CreateFolderAsync(FilePath.Parse("/one/.git/refs/heads"));
        await Commit("/one");
        while (reader.Lines.TryTake(out _)) { }
        Assert.Equal("tip", await reader.TipAsync("/one", "main", Until));
        Assert.Equal(new("/one", "main", null), await Next());
        var why = await Assert.ThrowsAsync<ArgumentException>(() => reader.TipAsync("/linked", "main", Until));
        Assert.EndsWith("/linked. Its repository is kept at D:/one/.git", why.Message);
        await reader.DisposeAsync();
    }

    // Three that fill one load and more, one too long and one that is not there: one program for the lengths and one for each load.
    [Fact]
    public async Task Many_files_take_a_few_programs_and_each_is_whole_too_long_or_missing()
    {
        var blobs = Enumerable.Range(1, 3).ToDictionary(i => new string((char)('0' + i), 40), i => Enumerable.Repeat((byte)('a' + i), 3 << 20).ToArray());
        files.CreateFolder(FilePath.Parse("/one"));
        var (big, none) = (new string('b', 40), new string('0', 40));
        var asked = new System.Collections.Concurrent.ConcurrentQueue<string>();
        await using var bus = await OpenAsync(async (io, ct) =>
        {
            asked.Enqueue(io.Arguments[^1]);
            foreach (var id in (await new StreamReader(io.Input).ReadToEndAsync(ct)).Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                var length = blobs.TryGetValue(id, out var content) ? content.Length : 5 << 20;
                await io.Output.WriteAsync(System.Text.Encoding.ASCII.GetBytes(id == none ? $"{id} missing\n" : $"{id} blob {length}\n"), ct);
                if (io.Arguments[^1] == "--batch") await io.Output.WriteAsync((byte[])[.. content!, (byte)'\n'], ct);
            }
            return 0;
        });
        var reader = Reads();
        var came = new Dictionary<string, (string? Text, string? Why)>();
        await reader.TextsAsync("/one", [.. blobs.Keys, big, none, .. blobs.Keys], (id, text, why) => came.Add(id, (text, why)), Until);
        Assert.Equal(["--batch-check", "--batch", "--batch"], asked);
        foreach (var (id, content) in blobs) Assert.Equal(System.Text.Encoding.ASCII.GetString(content), came[id].Text);
        Assert.Contains("size limit", came[big].Why);
        Assert.Contains("missing", came[none].Why);
        Assert.Equal(5, came.Count);
        await reader.DisposeAsync();
    }

    // The library opens a repository again for each object. On a share that takes many trips to the server, and Git makes them once.
    [Theory]
    [InlineData("D:/team/one", 4, true, 5, "")]
    [InlineData("//server/team/one", 3, true, 3, "ls-tree")]
    [InlineData("//server/team/one", 4, true, 0, "ls-tree --batch-check --batch")]
    [InlineData("//server/team/one", 4, false, 5, "")]
    public async Task Many_objects_on_a_share_are_read_by_Git_and_by_the_library_where_no_Git_runs(string real, int blobs, bool installed, int here, string by)
    {
        files.CreateFolder(FilePath.Parse("/one"));
        files.ResolveFolder = path => path.Text == "/one" ? FilePath.Parse(real) : null;
        var ids = Enumerable.Range(1, blobs).Select(i => new string((char)('0' + i), 40)).ToArray();
        var asked = new System.Collections.Concurrent.ConcurrentQueue<string>();
        var library = System.Reflection.DispatchProxy.Create<IRepository, Library>();
        ((Library)(object)library).Ids = ids;
        await using var bus = await OpenAsync(!installed ? null : async (io, ct) =>
        {
            var how = io.Arguments.First(a => a is "ls-tree" or "--batch-check" or "--batch");
            asked.Enqueue(how);
            foreach (var id in how == "ls-tree" ? ids : (await new StreamReader(io.Input).ReadToEndAsync(ct)).Split('\n', StringSplitOptions.RemoveEmptyEntries))
                await io.Output.WriteAsync(System.Text.Encoding.ASCII.GetBytes(how switch
                {
                    "ls-tree" => $"100644 blob {id}\t{id[0]}\0",
                    "--batch" => $"{id} blob 1\n{id[0]}\n",
                    _ => $"{id} blob 1\n",
                }), ct);
            return 0;
        }, new Opens(library));
        var reader = Reads();
        Assert.Equal(ids.ToDictionary(id => $"{id[0]}", id => id), await reader.FilesAsync("/one", "tip", Until));
        var came = new Dictionary<string, string?>();
        await reader.TextsAsync("/one", ids, (id, text, _) => came.Add(id, text), Until);
        Assert.Equal(ids.ToDictionary(id => id, id => (string?)$"{id[0]}"), came);
        Assert.Equal((here, by), (((Library)(object)library).Asked, string.Join(' ', asked)));
        await reader.DisposeAsync();
    }

    sealed class Opens(IRepository repository) : IRepositories
    {
        public IRepository Open(FilePath folder) => repository;
    }

    public class Library : System.Reflection.DispatchProxy
    {
        public string[] Ids { get; set; } = [];
        public int Asked;

        protected override object? Invoke(System.Reflection.MethodInfo? call, object?[]? args)
        {
            Interlocked.Increment(ref Asked);
            return call!.Name switch
            {
                nameof(IRepository.Files) => Ids.Select(id => ($"{id[0]}", "100644", id)).ToArray(),
                nameof(IRepository.Blob) => new[] { (byte)((string)args![0]!)[0] },
                _ => throw new NotSupportedException(call.Name),
            };
        }
    }
}
