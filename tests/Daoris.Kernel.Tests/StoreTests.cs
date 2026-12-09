using static Daoris.Kernel.Tests.Bench;
using Xunit;

namespace Daoris.Kernel.Tests;

public sealed class StoreTests
{
    [Fact]
    public void What_the_core_changed_reads_back_as_the_same_state()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start(name: "scheduler"));
        b.SetAttrs(c, new { roles = new[] { "reviewer" } });
        b.Send(b.Owner, Verb(Kinds.AddressBind, new { name = "window", holder = b.OwnerBox, observes = new { kind = "note@*" } }));
        b.Policy(Rule(Effect.Allow, "note@1", "*", new Test("msg.cmd", Op.Glob, Value.Of("git status*"))));
        var allowed = b.Send(a, new Message("note@1", Boxes.Of(c), "s1") { Attrs = Attrs.None.With("cmd", "git status"), Key = "k" });
        var held = b.Send(a, new Message("note@1", Boxes.Of(c), "s2"));
        var timer = b.Send(a, new Message("note@1", Boxes.Of(c), "s3") { Attrs = Attrs.None.With("cmd", "git status"), NotBefore = b.Now.AddHours(1) });
        b.Step(new Command.Nack(c, Boxes.Of(c), allowed.Seq));

        using var store = new SqliteStore(":memory:");
        store.Commit(b.All);
        var s = State.From(store.Load());

        Assert.Equal(b.S.LastSeq, s.LastSeq);
        Assert.Equal(b.S.LastPrincipal, s.LastPrincipal);
        Assert.Equal(b.S.Principals.Values.OrderBy(x => x.Id), s.Principals.Values.OrderBy(x => x.Id));
        Assert.Equal(b.S.Addresses["window"], s.Addresses["window"]);
        Assert.Equal(b.S.Conditions.All.Single().Match.When.Single(), s.Conditions.All.Single().Match.When.Single());
        Assert.Equal(b.Owner, s.Conditions.All.Single().SetBy);
        Assert.Equal(b.S.Requests.Keys, s.Requests.Keys);
        Assert.Equal(b.S.Pending[Boxes.Of(c)].Values, s.Pending[Boxes.Of(c)].Values);
        Assert.Equal(new[] { held.Seq }, s.Held.Keys);
        Assert.Equal(new[] { timer.Seq }, s.Timers.Keys);
        Assert.Equal(allowed, s.Keys[(a, "k")]);
    }

    [Fact]
    public void A_batch_that_cannot_be_written_writes_nothing()
    {
        var b = new Bench();
        b.Start();
        using var store = new SqliteStore(":memory:");
        store.Commit(b.All);
        var again = new Changes();
        var fresh = b.All.Messages[0] with { Seq = 9_999 };
        again.Messages.Add(fresh);                 // written first
        again.Messages.Add(b.All.Messages[0]);     // then refused: its seq is taken
        again.Principals.Add(new Principal(99, b.Owner, b.Owner, null, Attrs.None, b.Now));
        Assert.ThrowsAny<Exception>(() => store.Commit(again));
        Assert.Null(store.Get(9_999));
        Assert.DoesNotContain(99, State.From(store.Load()).Principals.Keys);
    }

    [Fact]
    public void A_timer_an_answer_released_is_still_released_after_a_restart()
    {
        var b = new Bench();
        var (a, c) = (b.Start(name: "a"), b.Start(name: "c"));
        var timer = b.Send(a, new Message("note@1", Boxes.Of(c), "s") { NotBefore = b.Now.AddHours(1) });
        b.Send(b.Owner, Answer(b.To(b.OwnerBox, Kinds.Ask).Single().Seq, "once"));
        using var store = new SqliteStore(":memory:");
        store.Commit(b.All);
        var s = State.From(store.Load());
        Core.Apply(s, Bench.Charter);
        var fired = Core.Step(s, new Command.Tick(), b.Now.AddHours(1)).Changes;
        Assert.Contains(fired.Decisions, d => d.Seq == timer.Seq && d.Outcome == "fired");   // not asked again after the restart
    }

    [Fact]
    public void One_record_has_one_kernel()
    {
        var path = Path.Combine(Path.GetTempPath(), $"daoris-kernel-{Guid.NewGuid():N}.db");
        try
        {
            using var first = new SqliteStore(path);
            Assert.ThrowsAny<Exception>(() => new SqliteStore(path));
        }
        finally
        {
            SqliteConnectionCleanup();
            foreach (var f in new[] { path, path + "-wal", path + "-shm" }) File.Delete(f);
        }
    }

    static void SqliteConnectionCleanup() => Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();

    [Fact]
    public void The_record_outlives_its_process_on_disk()
    {
        var path = Path.Combine(Path.GetTempPath(), $"daoris-kernel-{Guid.NewGuid():N}.db");
        try
        {
            var b = new Bench();
            b.Start(name: "scheduler");
            using (var store = new SqliteStore(path)) store.Commit(b.All);
            using (var store = new SqliteStore(path)) Assert.Equal("scheduler", State.From(store.Load()).Principals[2].Name);
        }
        finally
        {
            foreach (var f in new[] { path, path + "-wal", path + "-shm" }) File.Delete(f);
        }
    }
}
