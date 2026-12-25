using Microsoft.Data.Sqlite;
using static Daoris.Kernel.Tests.Bench;
using Xunit;

namespace Daoris.Kernel.Tests;

/// <summary>The record of an earlier build brought into a new home (note 227): what is in it goes on where it stood, though the services of this build read more kinds
/// than those of the one that wrote it.</summary>
public sealed class ImportTests : IDisposable
{
    readonly FakeClock clock = new();
    readonly string folder;
    string Old => Path.Combine(folder, "old.db");
    string Fresh => Path.Combine(folder, "fresh.db");

    public ImportTests()
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "Daoris.Rebuild.slnx"))) root = Path.GetDirectoryName(root)!;
        folder = Directory.CreateDirectory(Path.Combine(root, "_fixtures", $"import-{Guid.NewGuid():N}")).FullName;
    }

    public void Dispose() => Directory.Delete(folder, recursive: true);

    async Task Run(string path, Func<Handle, Task> act)
    {
        using var store = new SqliteStore(path);
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        await act(kernel.Attach(kernel.Members[0])).WaitAsync(Patience.Token);
    }

    void Stamp(int version)
    {
        using var db = new SqliteConnection($"Data Source={Old};Pooling=False");
        db.Open();
        using var stamp = db.CreateCommand();
        stamp.CommandText = $"CREATE TABLE IF NOT EXISTS meta(key TEXT PRIMARY KEY, value TEXT NOT NULL); INSERT OR REPLACE INTO meta VALUES('version','{version}')";
        stamp.ExecuteNonQuery();
    }

    void Bring(RecordText? moved = null, params (string, Message)[] last)
    {
        using var earlier = SqliteStore.Earlier(Old);
        earlier.ImportInto(Fresh, moved ?? ((_, _, text) => text), clock.Now, last);
    }

    static Task Work(Handle reader, params string[] kinds) => reader.DeclareAndJoinAsync("work", kinds, 10, FakeClock.Lease, startAtCommit: true);
    Message Asked(string key, string subject = "task-1") => new("act@1", subject) { Request = true, Key = key, Deadline = clock.Now.AddDays(1), Body = $$"""{"at":"C:/old/{{key}}"}""" };
    static async Task<Read> Next(Handle handle) => await handle.ReadAsync() ?? throw new InvalidOperationException("its reads ended");

    [Fact]
    public void The_version_is_told_by_the_file_alone_wherever_it_lies_and_whoever_has_it_open()
    {
        var odd = Directory.CreateDirectory(Path.Combine(folder, "数据 #1%20 [a]")).FullName;
        var record = Path.Combine(odd, "record.db");
        Assert.Null(SqliteStore.VersionAt(record));
        using (new SqliteStore(record)) { }
        var before = Directory.GetLastWriteTimeUtc(odd);
        Assert.Equal(SqliteStore.Version, SqliteStore.VersionAt(record));
        Assert.Equal((before, 1), (Directory.GetLastWriteTimeUtc(odd), Directory.GetFiles(odd).Length));
        using (new SqliteStore(record)) Assert.Equal(SqliteStore.Version, SqliteStore.VersionAt(record));
        File.WriteAllText(record, new string('x', 5000));
        Assert.Null(SqliteStore.VersionAt(record));
    }

    [Theory]
    [InlineData(42)]
    [InlineData(46)]
    public async Task What_was_read_stays_read_what_was_not_is_read_once_and_a_service_may_read_more_kinds_than_before(int version)
    {
        await Run(Old, async tester =>
        {
            await Work(tester, "act@1");
            var answered = tester.CallAsync(Asked("answered"));
            var first = await Next(tester);
            await tester.Acknowledge(first.Receipt, Done());
            Assert.NotNull((await answered).Reply);
            await tester.SendAdmittedAsync(Broadcast("told@1"));
            await tester.SendAdmittedAsync(Asked("begun"));
            using (var unit = tester.BeginUnit())
            {
                unit.Start((await Next(tester)).Receipt);
                await unit.CommitAsync();
            }
            await tester.SendAdmittedAsync(Asked("waiting"));
            await tester.SendAdmittedAsync(Broadcast("told@1"));
        });
        Stamp(version);
        var before = await File.ReadAllBytesAsync(Old);
        Bring((_, _, text) => text.Replace("C:/old", "D:/new"));
        Assert.Equal(before, await File.ReadAllBytesAsync(Old));

        // The person opens it long after.
        clock.Now += 3 * FakeClock.Lease;
        await Run(Fresh, async tester =>
        {
            await Work(tester, "act@1", "told@1", "more@1");
            // What was begun is there to go on with, as after any restart.
            var held = Assert.Single(tester.AtOpen(new("work")).Held);
            var waiting = await Next(tester);
            Assert.Equal(("waiting", """{"at":"D:/new/waiting"}"""), (waiting.Message.Message.Key, waiting.Message.Message.Body));
            await tester.Acknowledge(waiting.Receipt, Done());
            // Neither fact is news to a service that has only now begun to follow them.
            var told = await tester.SendAdmittedAsync(Broadcast("told@1"));
            Assert.Equal(told.Seq, (await Next(tester)).Message.Seq);
            var resumed = await tester.CallAsync(new(Kinds.TakeResume, "task-1") { Body = $$"""{"seq":{{held.Seq}},"group":"work"}""" });
            Assert.Equal("begun", resumed.Resumed!.Message.Message.Key);
            // Asked again under the same key, the first answer stands and nobody is asked twice.
            var again = await tester.CallAsync(Asked("answered") with { Body = """{"at":"D:/new/answered"}""" });
            Assert.Equal("done@1", again.Reply!.Message.Kind);
        });
    }

    [Fact]
    public async Task Once_its_service_has_said_what_it_reads_an_imported_group_changes_no_more_than_any_other()
    {
        await Run(Old, tester => Work(tester, "act@1"));
        Stamp(46);
        Bring();
        await Run(Fresh, tester => Work(tester, "act@1", "more@1"));
        await Run(Fresh, async tester =>
        {
            var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => Work(tester, "act@1"));
            Assert.Contains("a new subscription is a new group", refused.Message);
        });
    }

    [Fact]
    public async Task What_a_service_had_yet_to_tell_is_read_as_its_own_word_and_opens_no_run()
    {
        var charter = Charter.Of([new Service("shop", ["shop.shut@1"], [], [])]);
        using (var store = new SqliteStore(Old))
        await using (Microkernel.Open(store, clock, charter, FakeClock.Retry, FakeClock.Lease)) { }
        Bring(null, ("shop", Broadcast("shop.shut@1")));
        using var fresh = new SqliteStore(Fresh);
        var told = fresh.Get(fresh.Broadcasts(0, long.MaxValue).Single(f => f.Kind == "shop.shut@1").Seq)!;
        Assert.Equal(charter.Members[0], fresh.Load().Consumers.Single(c => c.Id == told.From).Attrs);
        Assert.Single(fresh.Broadcasts(0, long.MaxValue), f => f.Kind == Kinds.Opened);
    }

    [Theory]
    [InlineData(41, "version 41")]
    [InlineData(1000, "version 1000")]
    public void A_record_this_build_cannot_bring_along_is_refused_by_its_version(int version, string named)
    {
        Stamp(version);
        Assert.Contains(named, Assert.Throws<InvalidOperationException>(() => Bring()).Message);
        Assert.False(File.Exists(Fresh));
    }
}
