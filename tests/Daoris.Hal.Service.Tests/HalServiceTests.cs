using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using Daoris.Hal.Protocol;
using Daoris.Kernel;
using Daoris.Testing;
using Xunit;

namespace Daoris.Hal.Service.Tests;

public sealed class HalServiceTests
{
    [Fact]
    public async Task Load_is_a_fresh_gated_read_and_group_end_returns_the_final_measurement()
    {
        await using var rig = await Rig.Open();
        var hal = rig.Hal;
        var first = (await hal.LoadAsync([], rig.Until)).Value!;
        rig.Load.MemoryAvailable /= 2;
        rig.Clock.Now += FakeClock.Retry;
        var next = (await hal.LoadAsync([], rig.Until)).Value!;
        Assert.Equal(first.MemoryAvailable / 2, next.MemoryAvailable);
        Assert.Equal(rig.Load.Busy, (next.ProcessorBusy - first.ProcessorBusy) / (next.ProcessorTime - first.ProcessorTime));
        Assert.Equal(rig.Load.Processors, next.Processors);

        var group = await rig.Group("task");
        using var streams = (await hal.StartAsync(Stub, ["alloc 7; busy 250; print ready; hang"], "/work", NoVariables,
            default, rig.Until, group: group)).Value!.Streams!;
        Assert.Equal("ready", await new StreamReader(streams.Output).ReadLineAsync(Patience.Token));
        var running = (await hal.LoadAsync([group], rig.Until)).Value!.Groups[group];
        var final = (await hal.EndGroupAsync(group, rig.Until)).Value!;
        Assert.Equal(7L << 20, running.Memory);
        Assert.Equal(running.Memory, final.MemoryPeak);
        Assert.Equal(TimeSpan.FromMilliseconds(250), final.Processor);
        Assert.Equal(0, final.Memory);
        Assert.Empty((await hal.LoadAsync([group], rig.Until)).Value!.Groups);
        Assert.All(rig.Record().Where(m => m.Subject == HalProtocol.Machine && m.Kind is HalProtocol.Load or HalProtocol.Done), m =>
        {
            Assert.Empty(m.Body);
            Assert.Equal(Attrs.None, m.Attrs);
        });
        await rig.Policy("deny", new Condition(0, Effect.Deny, new Match(HalProtocol.Load, [])));
        Assert.Equal(Fault.Refused, (await hal.LoadAsync([], rig.Until)).Fault);
    }

    [Fact]
    public async Task A_start_that_names_a_site_runs_there_and_one_that_is_not_here_is_told_so()
    {
        await using var rig = await Rig.Open(around: processes => { ((FakeProcesses)processes).Sites = new(); return processes; });
        var sites = (await rig.Hal.SitesAsync(rig.Until)).Value!;
        Assert.Equal(("Here", new ProgramSite(FakeSites.Garden, "Hill: Garden")), (sites.Here, Assert.Single(sites.Others)));
        var there = (await rig.Hal.EnvironmentAsync(rig.Until, site: FakeSites.Garden)).Value!;
        Assert.Equal((FakeSites.Garden, "Hill: Garden", StringComparison.Ordinal, "ask"), (there.Site!.Id, there.Site.Called, there.Names, Assert.Single(there.LoopbackGet!)));

        var environment = there.Start(new Dictionary<string, string> { ["WORK_HOME"] = "~/work" });
        var group = await rig.Group("there");
        using var streams = (await rig.Hal.StartAsync(Stub, ["cwd; env WORK_HOME"], there.Folder("/work"), environment, default, rig.Until, group: group, site: FakeSites.Garden)).Value!.Streams!;
        Assert.Equal(["/mnt/here/work", "/people/me/work"], (await new StreamReader(streams.Output).ReadToEndAsync(Patience.Token))
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        Assert.True((await rig.Hal.LoadAsync([group], rig.Until)).Value!.Groups[group].Partial);
        Assert.True((await rig.Hal.EndGroupAsync(group, rig.Until)).Value!.Partial);

        Assert.Equal(Fault.NotFound, (await rig.Hal.EnvironmentAsync(rig.Until, site: "hill:2")).Fault);
        Assert.Equal(Fault.NotFound, (await rig.Hal.StartAsync(Stub, ["exit 0"], "/work", NoVariables, default, rig.Until, site: "hill:2")).Fault);
    }

    [Fact]
    public async Task A_site_slow_to_start_holds_up_neither_the_acts_after_a_withdrawal_nor_the_stop()
    {
        var starting = Channel.CreateUnbounded<bool>();
        var sites = new FakeSites { Starting = cancel => { starting.Writer.TryWrite(true); return Task.Delay(Timeout.Infinite, cancel); } };
        await using var rig = await Rig.Open(around: processes => { ((FakeProcesses)processes).Sites = sites; return processes; });   // one act at once
        using var withdraw = new CancellationTokenSource();
        var withdrawn = rig.Hal.EnvironmentAsync(rig.Until, withdraw.Token, FakeSites.Garden);
        await starting.Reader.ReadAsync(Patience.Token);
        withdraw.Cancel();
        Assert.Equal(Fault.Ended, (await withdrawn.WaitAsync(Patience.Token)).Fault);
        Assert.True((await rig.Hal.SitesAsync(rig.Until).WaitAsync(Patience.Token)).Done);

        var cut = rig.Hal.EnvironmentAsync(rig.Until, site: FakeSites.Garden);
        await starting.Reader.ReadAsync(Patience.Token);
        await rig.StopHal();
        Assert.Equal(Fault.Interrupted, (await cut.WaitAsync(Patience.Token)).Fault);
    }

    [Fact]
    public async Task Measuring_a_group_does_not_block_ending_another_group()
    {
        await using var rig = await Rig.Open(many: 2, around: p => new Loose(p) { HoldMeasure = true });
        var loose = rig.Loose;
        var group = await rig.Group("job");
        var other = await rig.Group("other");
        var reading = rig.Hal.LoadAsync([group], rig.Until, Patience.Token);
        try
        {
            await loose.Began.WaitAsync(Patience.Token);
            Assert.True((await rig.Hal.EndGroupAsync(other, rig.Until).WaitAsync(Patience.Token)).Done);
        }
        finally { loose.LetGo(); }
        Assert.Contains(group, (await reading).Value!.Groups.Keys);
    }

    [Fact]
    public async Task A_program_that_takes_all_its_time_to_end_is_still_counted_and_holds_up_no_act()
    {
        await using var rig = await Rig.Open();   // one act at once
        var grace = new ProgramGrace(TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(10));
        var group = await rig.Group("job");
        using var streams = (await rig.Hal.StartAsync(Stub, ["alloc 7; onbreak ignore; print ready; echo; hang"], "/work", NoVariables, grace, rig.Until, group)).Value!.Streams!;
        var output = new StreamReader(streams.Output);
        Assert.Equal("ready", await output.ReadLineAsync(Patience.Token));
        var ends = new[] { rig.Hal.EndGroupAsync(group, rig.Until), rig.Hal.EndGroupAsync(group, rig.Until) };
        var asked = rig.Clock.Now + grace.AfterInput;
        await rig.Clock.UntilWaiting(asked, Patience.Token);
        Assert.Equal(7L << 20, (await rig.Hal.LoadAsync([group], rig.Until)).Value!.Groups[group].Memory);
        Assert.Equal(Fault.GroupEnded, (await rig.Hal.StartAsync(Stub, ["exit 0"], "/work", NoVariables, default, rig.Until, group)).Fault);
        rig.Clock.Now = asked;
        Assert.Equal("break", await output.ReadLineAsync(Patience.Token));   // asked once its input's end moved it to nothing
        await rig.Clock.UntilWaiting(asked + grace.AfterAsk, Patience.Token);
        Assert.True((await rig.Hal.StatAsync("/work", rig.Until)).Done);
        Assert.All(ends, end => Assert.False(end.IsCompleted));
        rig.Clock.Now = asked + grace.AfterAsk;
        Assert.All(await Task.WhenAll(ends).WaitAsync(Patience.Token), end => Assert.True(end.Done));
        Assert.Null(await output.ReadLineAsync(Patience.Token));   // one grace, whoever else ended it meanwhile
        Assert.Equal("Killed", Text(await rig.Told(), HalProtocol.AttrNames.End));
        Assert.Empty((await rig.Hal.LoadAsync([group], rig.Until)).Value!.Groups);
    }

    [Fact]
    public async Task Where_no_ask_can_go_out_a_program_is_killed_with_no_wait()
    {
        await using var rig = await Rig.Open(around: processes => { ((FakeProcesses)processes).Asks = false; return processes; });
        var program = (await rig.Hal.StartAsync(Stub, ["onbreak 7; hang"], "/work", NoVariables, ProgramGrace.WhenAsked, rig.Until)).Value!;
        program.Streams!.Dispose();
        Assert.Equal("Killed", Text(await rig.Told(), HalProtocol.AttrNames.End));   // the clock never moved
    }

    [Fact]
    public async Task A_program_let_go_while_nobody_reads_it_still_finishes_what_it_says()
    {
        await using var rig = await Rig.Open();
        var program = (await rig.Hal.StartAsync(Stub, ["readline; bulk 1000000; exit 5"], "/work", NoVariables, ProgramGrace.AtInputsEnd, rig.Until)).Value!;
        program.Streams!.Dispose();
        var ended = await rig.Told();
        Assert.Equal(("Finished", 5d), (Text(ended, HalProtocol.AttrNames.End), Number(ended, HalProtocol.AttrNames.Code)));
    }

    [Fact]
    public async Task A_start_that_does_not_say_how_long_it_is_given_to_end_is_refused()
    {
        await using var rig = await Rig.Open(around: processes => new Loose(processes));
        var start = new Message(HalProtocol.Start, Stub)
        {
            Attrs = Attrs.None.With(HalProtocol.AttrNames.Program, Stub).With(HalProtocol.AttrNames.Cwd, "/work").With(HalProtocol.AttrNames.AfterInput, 0),
        };
        Assert.Equal("BadName", await rig.Raw(start));
        Assert.Equal("BadName", await rig.Raw(start with { Attrs = start.Attrs.With(HalProtocol.AttrNames.AfterAsk, -1) }));
        Assert.Null(await rig.Raw(start with { Attrs = start.Attrs.With(HalProtocol.AttrNames.AfterAsk, 0).With(HalProtocol.AttrNames.Args, Value.List(["exit 0"])) }));
        Assert.Equal(ExitKind.Finished, (await (await rig.Loose.Next()).Exited.WaitAsync(Patience.Token)).Kind);   // the only one started
    }

    static long GeneratedBy(string name)
    {
        Assert.StartsWith("~", name);
        return long.Parse(name[1..]);
    }

    [Fact]
    public async Task A_caller_with_no_read_loop_makes_stats_moves_and_deletes_through_hal()
    {
        await using var rig = await Rig.Open();
        var hal = rig.Hal;
        Assert.True((await hal.CreateFolderAsync("/work/sub", rig.Until)).Done);
        Assert.True((await hal.StatAsync("/work/sub", rig.Until)).Value!.Folder);
        await rig.Files.WriteWholeAsync(FilePath.Parse("/work/a.txt"), "seven b"u8.ToArray());
        var written = (await hal.StatAsync("/work/a.txt", rig.Until)).Value!;
        Assert.Equal((false, 7L), (written.Folder, written.Length));
        Assert.True((await hal.MoveAsync("/work/a.txt", "/work/b.txt", rig.Until)).Done);
        Assert.Equal("seven b"u8.ToArray(), await rig.Files.ReadAsync(FilePath.Parse("/work/b.txt")));
        Assert.True((await hal.DeleteAsync("/work/b.txt", rig.Until)).Done);
        var gone = await hal.StatAsync("/work/b.txt", rig.Until);
        Assert.True(gone.Done);
        Assert.Null(gone.Value);

        await rig.Tester.SendAsync(new Message("note@1", "marker") { About = rig.CallerId });
        Assert.Equal("marker", (await rig.Told()).Subject);   // the kernel answered each call: nothing of them was the caller's to read
    }

    [Fact]
    public async Task A_tree_delete_bound_to_an_identity_spares_a_replacement()
    {
        await using var rig = await Rig.Open();
        const string path = "/work/copy";
        var hal = rig.Hal;
        await hal.CreateFolderAsync(path, rig.Until);
        var identity = (await hal.StatAsync(path, rig.Until)).Value!.Identity!;
        await hal.MoveAsync(path, "/work/aside", rig.Until);
        await hal.CreateFolderAsync(path, rig.Until);
        var delete = await hal.DeleteAsync(path, rig.Until, recursive: true, identity: identity);
        Assert.Equal(Fault.Taken, delete.Fault);
        Assert.NotNull((await hal.StatAsync(path, rig.Until)).Value);
    }

    [Fact]
    public void The_client_reads_the_platforms_faults_by_their_names() =>
        Assert.Equal(Enum.GetNames<FileFaultKind>().Union(Enum.GetNames<StartFailure>()), Enum.GetNames<Fault>().TakeWhile(f => f != nameof(Fault.Refused)));

    [Fact]
    public async Task A_reply_the_client_cannot_read_ends_its_call_as_other()
    {
        await using var rig = await Rig.Open(serve: false);
        var calls = new[] { rig.Hal.StatAsync("/a.txt", rig.Until), rig.Hal.StatAsync("/b.txt", rig.Until) };
        foreach (var (kind, body) in new[] { (HalProtocol.Done, "not json"), ("hal.odd@1", "") })
        {
            var act = (await rig.HalHandle.ReadAsync().WaitAsync(Patience.Token))!;
            await rig.HalHandle.Acknowledge(act.Receipt, new Message(kind, act.Message.Message.Subject) { Body = body });
        }
        Assert.All(await Task.WhenAll(calls).WaitAsync(Patience.Token), r => Assert.Equal(Fault.Other, r.Fault));
    }

    [Fact]
    public async Task An_act_the_gate_denies_never_reaches_the_platform()
    {
        await using var rig = await Rig.Open();
        await rig.Files.CreateFolderAsync(FilePath.Parse("/work"));
        await rig.Files.WriteWholeAsync(FilePath.Parse("/work/a.txt"), new byte[] { 1 });
        static Condition Guard(string kind, string name, string value = "/work/.env") =>
            new(0, Effect.Deny, new Match(kind, [new Test($"msg.{name}", Op.Eq, Value.Of(value))]));
        await rig.Policy("guard", Guard(HalProtocol.Folder, HalProtocol.AttrNames.Path), Guard(HalProtocol.Move, HalProtocol.AttrNames.Target), Guard(HalProtocol.Link, HalProtocol.AttrNames.Target), Guard(HalProtocol.OpenLease, HalProtocol.AttrNames.Path),
            Guard(HalProtocol.OpenLease, HalProtocol.AttrNames.Write, "true"), Guard(HalProtocol.OpenWatch, HalProtocol.AttrNames.Path, "/work"));
        CallResult[] refused =
        [
            await rig.Hal.CreateFolderAsync("/work/.env", rig.Until), await rig.Hal.MoveAsync("/work/a.txt", "/work/.env", rig.Until),
            await rig.Hal.LinkFolderAsync("/work/link", "/work/.env", rig.Until),
            await rig.Hal.OpenLeaseAsync("/work/.env", rig.Until), await rig.Hal.OpenLeaseAsync("/work", rig.Until, write: true),
            await rig.Hal.WatchAsync("/work", 1, rig.Until),   // each open the platform would have answered done: none is handed
        ];
        Assert.All(refused, r => Assert.Equal(Fault.Refused, r.Fault));
        var flagged = new Message(HalProtocol.Delete, "/work/a.txt") { Attrs = Attrs.None.With(HalProtocol.AttrNames.Path, "/work/a.txt").With(HalProtocol.AttrNames.Recursive, 1) };
        Assert.Equal("BadName", await rig.Raw(flagged));   // a flag of another kind than a rule reads: nothing is deleted
        Assert.NotNull(await rig.Files.StatAsync(FilePath.Parse("/work/a.txt")));
        Assert.Null(await rig.Files.StatAsync(FilePath.Parse("/work/.env")));
    }

    [Fact]
    public async Task What_came_beside_an_act_and_fails_as_it_closes_does_not_end_the_service()
    {
        await using var rig = await Rig.Open();
        var stat = new Message(HalProtocol.Stat, "/work") { Attrs = Attrs.None.With(HalProtocol.AttrNames.Path, "/work") };
        Assert.Null(await rig.Raw(stat, new Disposing(() => throw new IOException("the disk is full"))));
        Assert.True((await rig.Hal.StatAsync("/work", rig.Until)).Done);
    }

    /// <summary>What a caller attaches, doing what it is given as it is disposed (on the kernel's loop, where the kernel drops it).</summary>
    sealed class Disposing(Action dispose) : IDisposable
    {
        public void Dispose() => dispose();
    }

    [Fact]
    public async Task Acts_on_other_paths_run_side_by_side_up_to_the_number_given_and_the_next_is_read_once_one_ends()
    {
        var held = await Held.Over("/a.txt", "/b.txt", "/c.txt");
        await using var rig = await Rig.Open(held, many: 2);
        var deletes = new[] { "/a.txt", "/b.txt", "/c.txt" }.Select(p => rig.Hal.DeleteAsync(p, rig.Until)).ToList();
        var (one, two) = (await held.Next(), await held.Next());
        one.LetGo();
        var last = await held.Next();
        Assert.Equal(("/c.txt", 1), (last.Path.Text, last.Beside));   // read once one of two in flight ended: one beside it
        two.LetGo();
        last.LetGo();
        Assert.All(await Task.WhenAll(deletes).WaitAsync(Patience.Token), r => Assert.True(r.Done));
    }

    [Fact]
    public async Task Folders_that_never_answer_hold_up_no_program_and_programs_no_folder()
    {
        var held = await Held.Over("/a.txt");
        await using var rig = await Rig.Open(held, around: processes => new Loose(processes, hold: true));   // one of each at once
        var delete = rig.Hal.DeleteAsync("/a.txt", rig.Until);
        var asleep = await held.Next();
        Assert.True((await rig.Hal.EnvironmentAsync(rig.Until).WaitAsync(Patience.Token)).Done);
        var start = rig.Hal.StartAsync(Stub, ["exit 0"], "/work", NoVariables, default, rig.Until);
        await rig.Loose.Began.WaitAsync(Patience.Token);
        asleep.LetGo();
        Assert.True((await delete.WaitAsync(Patience.Token)).Done);
        Assert.True((await rig.Hal.StatAsync("/work", rig.Until).WaitAsync(Patience.Token)).Done);
        Assert.False(start.IsCompleted);
        rig.Loose.LetGo();
        (await start.WaitAsync(Patience.Token)).Value!.Streams!.Dispose();
    }

    [Fact]
    public async Task Acts_on_a_path_and_a_folder_above_it_run_in_the_order_read_and_a_request_s_end_stops_a_tree_delete()
    {
        var held = await Held.Over("/a/x.txt");
        await using var rig = await Rig.Open(held, many: 3);
        var file = rig.Hal.DeleteAsync("/a/x.txt", rig.Until);
        var first = await held.Next();
        using var withdraw = new CancellationTokenSource();
        var delete = rig.Hal.DeleteAsync("/a", rig.Until, recursive: true, cancel: withdraw.Token);
        Assert.True((await rig.Hal.StatAsync("/b", rig.Until)).Done);   // read after the folder's delete, on another path: done beside the file's
        first.LetGo();
        Assert.True((await file.WaitAsync(Patience.Token)).Done);
        var deleting = await held.Next();
        Assert.Equal(("/a", true, 0), (deleting.Path.Text, deleting.Tree, deleting.Beside));
        withdraw.Cancel();
        Assert.Equal(Fault.Ended, (await delete.WaitAsync(Patience.Token)).Fault);
        Assert.True(deleting.Token.IsCancellationRequested);
    }

    [Fact]
    public async Task Hal_carries_out_the_act_it_took_and_never_a_watching_groups_read_of_it()
    {
        var held = new Held(new MemoryFiles());
        await using var rig = await Rig.Open(held);
        await rig.Verb(Kinds.GroupCreate, JsonSerializer.Serialize(new { name = "hal.copies", kinds = new[] { "file.*" }, watches = true }));
        await rig.Verb(Kinds.GroupJoin, JsonSerializer.Serialize(new { group = "hal.copies", consumer = rig.HalHandle.Consumer }));   // Hal also watches each file act
        var delete = rig.Hal.DeleteAsync("/work", rig.Until);
        (await held.Next()).LetGo();
        Assert.True((await delete.WaitAsync(Patience.Token)).Done);
        var (after, copy) = (rig.Hal.StatAsync("/", rig.Until), held.Next());   // the stat is read after the watching read, and carried out once its turn ends
        var first = await Task.WhenAny(after, copy);
        if (first == copy) (await copy).LetGo();
        Assert.Same(after, first);   // the watching read never reached the platform
    }

    [Fact]
    public async Task An_act_that_runs_past_its_lease_is_renewed_while_it_runs_at_once_again_where_its_renewals_batch_was_refused_and_answered()
    {
        var held = await Held.Over("/a.txt");
        await using var rig = await Rig.Open(held);
        var first = rig.Clock.Now + FakeClock.Lease / 2;
        var taken = rig.Store.Until(c =>
        {
            if (!c.Taken.Any(t => t.Group == HalService.Folders)) return false;
            rig.Clock.Now = first - FakeClock.Retry;
            return true;
        });
        var delete = rig.Hal.DeleteAsync("/a.txt", rig.Until);
        await taken;
        var deleting = await held.Next();
        await rig.Clock.UntilWaiting(first, Patience.Token);
        try { Assert.Equal(first, rig.Clock.NextDue); }
        catch { deleting.LetGo(); throw; }
        Task<Sent>? lost = null;
        // Queue both on the kernel loop, so no batch can split the renewal from the refused note.
        await rig.Tester.SendAsync(new Message(null!, "held"), new Disposing(() =>
        {
            rig.Clock.Now = first;
            lost = rig.Turn();
            rig.Store.FailOnce(_ => true, new IOException("the disk is full"));
        })).WaitAsync(Patience.Token);
        await Assert.ThrowsAsync<IOException>(() => lost!.WaitAsync(Patience.Token));
        for (var i = 0; i < 2; i++)   // a lease and a half in all, half a lease at a time, each step stepped by the kernel before the next
        {
            var half = rig.Clock.Now + FakeClock.Lease / 2;
            await rig.Clock.UntilWaiting(half, Patience.Token);
            rig.Clock.Now = half;
            await rig.Turn();
        }
        deleting.LetGo();
        Assert.True((await delete.WaitAsync(Patience.Token)).Done);
    }

    [Fact]
    public async Task An_end_notice_whose_sweep_runs_past_a_lease_is_renewed_while_it_runs_and_never_interrupted()
    {
        var held = new Held(new MemoryFiles());
        await using var rig = await Rig.Open(held);
        var a = await rig.Caller("a");
        _ = (await a.Hal.WatchAsync("/work", 4, rig.Until)).Value!;   // held by a until its end sweeps it
        var acknowledged = rig.Store.Until(c => c.Untaken.Exists(t => t.Group == HalService.Ends));
        await rig.End(a.Id);
        var notice = rig.Record().FindLastIndex(m => m.Kind == Kinds.ConsumerEnded && m.Attrs["consumer"] is Value.Number n && n.V == a.Id) + 1;
        var lapsed = rig.Store.Until(c => c.Decisions.Exists(d => d.Seq == notice && d.Outcome == "interrupted"));   // before any time passes: none can lapse yet
        var releasing = await held.Next();   // the sweep waits on the watch's release
        for (var i = 0; i < 2; i++)   // a lease, half at a time, each step stepped by the kernel before the next
        {
            rig.Clock.Now += FakeClock.Lease / 2;
            await rig.Turn();
        }
        releasing.LetGo();
        await acknowledged;
        Assert.False(lapsed.IsCompleted);   // its take renewed while its sweep ran
    }

    const string Stub = "/tools/stub";   // the behaviour stub, as the stand-in holds it

    static readonly Dictionary<string, string> NoVariables = [];

    static string? Text(Message m, string name) => (m.Attrs[name] as Value.Text)?.V;

    static double? Number(Message m, string name) => (m.Attrs[name] as Value.Number)?.V;

    static Task<string?> Line(Stream output) => new StreamReader(output).ReadLineAsync(Patience.Token).AsTask();

    /// <summary>An echoing program answers what it is sent: it still runs.</summary>
    static async Task Echoes(ProgramStreams program, string word)
    {
        await program.Input.WriteAsync(Encoding.UTF8.GetBytes(word + "\n"));
        await program.Input.FlushAsync();
        Assert.Equal(word, await Line(program.Output));
    }

    [Fact]
    public async Task A_start_a_rule_denies_by_its_program_folder_variable_or_group_never_reaches_the_platform()
    {
        await using var rig = await Rig.Open();
        var hal = rig.Hal;
        await rig.Files.CreateFolderAsync(FilePath.Parse("/secret"));
        var group = await rig.Group("launch");
        static Condition Deny(string name, Op op, string value) =>
            new(0, Effect.Deny, new Match(HalProtocol.Start, [new Test($"msg.{name}", op, Value.Of(value))]));
        await rig.Policy("guard", Deny(HalProtocol.AttrNames.Program, Op.Eq, "/tools/tool"), Deny(HalProtocol.AttrNames.Cwd, Op.Eq, "/secret"), Deny(HalProtocol.AttrNames.Env, Op.Has, "TOKEN=x"),
            Deny(HalProtocol.AttrNames.Group, Op.Eq, group));
        CallResult[] refused =
        [
            await hal.StartAsync("/tools/tool", ["exit 0"], "/work", NoVariables, default, rig.Until),   // a program the platform would not find: refused, not NotFound
            await hal.StartAsync(Stub, ["exit 0"], "/secret", NoVariables, default, rig.Until),
            await hal.StartAsync(Stub, ["exit 0"], "/work", new Dictionary<string, string> { ["TOKEN"] = "x" }, default, rig.Until),
            await hal.StartAsync(Stub, ["exit 0"], "/work", NoVariables, default, rig.Until, group: group),
        ];
        Assert.All(refused, r => Assert.Equal(Fault.Refused, r.Fault));
    }

    [Fact]
    public async Task Bytes_flow_both_ways_between_a_caller_and_its_program_outside_the_record_and_its_environment_travels_in_the_act()
    {
        await using var rig = await Rig.Open();
        var (hal, line, value) = (rig.Hal, $"line-{Guid.NewGuid():N}", $"value={Guid.NewGuid():N}");
        using var echo = (await hal.StartAsync(Stub, ["readline; exit 0"], "/work", NoVariables, default, rig.Until)).Value!.Streams!;
        await Echoes(echo, line);

        var required = (await hal.EnvironmentAsync(rig.Until)).Value!;   // the caller copies what the platform needs into its start
        var given = required.Start(new Dictionary<string, string> { ["DAORIS_VALUE"] = value });
        using var env = (await hal.StartAsync(Stub, ["env SystemRoot; env DAORIS_VALUE; exit 0"], "/work", given, default, rig.Until)).Value!.Streams!;
        var output = new StreamReader(env.Output);
        Assert.Equal(new string?[] { required.Variables["SystemRoot"], value }, new[] { await output.ReadLineAsync(Patience.Token), await output.ReadLineAsync(Patience.Token) });
        var split = await hal.StartAsync(Stub, ["exit 0"], "/work", new Dictionary<string, string> { ["A=B"] = "c" }, default, rig.Until);

        var record = rig.Record();   // each variable split at its first `=`: the value keeps its own, and a name holding one is never sent
        Assert.Equal((Fault.Unrepresentable, 2), (split.Fault, record.Count(m => m.Kind == HalProtocol.Start)));
        Assert.Contains(record, m => m.Kind == HalProtocol.Start && m.Attrs[HalProtocol.AttrNames.Env] is Value.Texts names && names.V.Contains($"DAORIS_VALUE={value}"));
        Assert.All(record, m => Assert.DoesNotContain(line, m.Body + m.Text + m.Attrs.ToJson()));
    }

    [Theory]
    [InlineData(StringComparison.OrdinalIgnoreCase)]
    [InlineData(StringComparison.Ordinal)]
    public async Task A_start_built_over_the_environment_tells_its_variables_apart_as_the_system_does(StringComparison names)
    {
        await using var rig = await Rig.Open(around: processes => { ((FakeProcesses)processes).VariableNames = names; return processes; });
        var system = (await rig.Hal.EnvironmentAsync(rig.Until)).Value!;
        var env = system.Start(new Dictionary<string, string> { ["Path"] = "/wide" }, new Dictionary<string, string> { ["PATH"] = "/narrow" });

        // Windows takes the two spellings for one variable, the later laid winning; a case-sensitive system keeps both.
        Assert.Equal(names, system.Names);
        Assert.Equal(names == StringComparison.Ordinal ? new[] { "PATH", "Path", "SystemRoot" } : ["Path", "SystemRoot"], env.Keys.Order(StringComparer.Ordinal));
        Assert.Equal("/narrow", env["PATH"]);
        Assert.Equal(names == StringComparison.Ordinal ? null : "/narrow", ProgramEnvironment.Binding(env, "path", system.Comparer)?.Value);
    }

    [Fact]
    public async Task A_start_is_built_over_what_the_person_has_now_and_Daoris_s_own_over_what_the_system_needs()
    {
        await using var rig = await Rig.Open(around: processes => { ((FakeProcesses)processes).VariableNames = StringComparison.OrdinalIgnoreCase; return processes; });
        rig.Person = new Dictionary<string, string> { ["Path"] = "/before", ["USERPROFILE"] = "/people/me", ["SYSTEMROOT"] = "/elsewhere", ["JAVA_HOME"] = "/java" };
        var before = (await rig.Hal.EnvironmentAsync(rig.Until)).Value!;
        Assert.Equal(["JAVA_HOME", "Path", "SystemRoot", "USERPROFILE"], before.Variables.Keys.Order(StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase);
        // What an account or a role sets goes over it.
        Assert.Equal("/mine", before.Start(new Dictionary<string, string> { ["Java_Home"] = "/mine" })["JAVA_HOME"]);
        // What the system says it needs is the system's to say.
        Assert.Equal(("/before", "/people/me", "C:/work/Windows"), (before.Start()["PATH"], before.Profile, before.Start()["SystemRoot"]));
        Assert.Equal(["Path", "SystemRoot"], before.Bare.Start().Keys.Order(StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase);

        // Installed while Daoris is open.
        rig.Person = new Dictionary<string, string> { ["PATH"] = "/before;/after" };
        var after = (await rig.Hal.EnvironmentAsync(rig.Until)).Value!;
        Assert.Equal(("/before;/after", null), (after.Start()["PATH"], after.Profile));
    }

    [Fact]
    public async Task A_program_that_finishes_one_that_ends_as_asked_and_one_killed_are_each_told_at_tell_after_its_start_is_answered_and_caused_by_it()
    {
        await using var rig = await Rig.Open(around: processes => new Loose(processes) { EndsFirst = spec => spec.Arguments[0] == "exit 3" });
        var (hal, listener) = (rig.Hal, await rig.Caller("listener"));
        async Task<ProgramStarted> Start(string script, ProgramGrace grace = default, long? tell = null) =>
            (await hal.StartAsync(Stub, [script], "/work", NoVariables, grace, rig.Until, tell: tell, tag: script)).Value!;
        var finishes = await Start("exit 3", tell: listener.Id);   // it ended before its start was answered
        var stopped = await Start("onbreak 7; print ready; hang", ProgramGrace.WhenAsked);
        var killed = await Start("hang");
        Assert.Equal("ready", await Line(stopped.Streams!.Output));   // it took the signal before the ask
        stopped.Streams.Dispose();
        killed.Streams!.Dispose();

        var told = new Dictionary<string, Message> { [finishes.Tree] = await rig.Told(listener.Handle) };
        for (var each = 0; each < 2; each++)
            if (await rig.Told() is var m && Text(m, HalProtocol.AttrNames.Tree) is { } tree) told[tree] = m;
        Assert.Equal("exit 3", Text(told[finishes.Tree], HalProtocol.AttrNames.Tag));
        Assert.Equal("hang", Text(told[killed.Tree], HalProtocol.AttrNames.Tag));
        Assert.Equal(("Finished", 3d), (Text(told[finishes.Tree], HalProtocol.AttrNames.End), Number(told[finishes.Tree], HalProtocol.AttrNames.Code)));
        Assert.Equal(("Stopped", 7d), (Text(told[stopped.Tree], HalProtocol.AttrNames.End), Number(told[stopped.Tree], HalProtocol.AttrNames.Code)));
        Assert.Equal("Killed", Text(told[killed.Tree], HalProtocol.AttrNames.End));
        Assert.All(told, t => Assert.Equal((HalProtocol.ProcEnded, GeneratedBy(t.Key), rig.CallerId, Stub),
            (t.Value.Kind, t.Value.Re, (long)Number(t.Value, HalProtocol.AttrNames.For)!, Text(t.Value, HalProtocol.AttrNames.Program))));   // a tree in no group is named by its start
        var record = rig.Record();
        int At(string kind, Func<Message, long?> about, string tree) => record.FindIndex(m => m.Kind == kind && about(m) == GeneratedBy(tree));
        Assert.All(told.Keys, tree => Assert.InRange(At(HalProtocol.Done, m => m.Re, tree), 0, At(HalProtocol.ProcEnded, m => m.Re, tree) - 1));
    }

    [Fact]
    public async Task Another_open_cannot_replace_a_group()
    {
        await using var rig = await Rig.Open();
        await rig.Group("launch");
        Assert.Equal(Fault.Taken, (await rig.Hal.OpenGroupAsync("launch", rig.Until)).Fault);
    }

    [Fact]
    public async Task An_end_before_the_open_is_done_and_bars_the_name_only_for_this_hal()
    {
        await using var rig = await Rig.Open();
        Assert.True((await rig.Hal.EndGroupAsync("lost", rig.Until)).Done);
        Assert.Equal(Fault.Taken, (await rig.Hal.OpenGroupAsync("lost", rig.Until)).Fault);
        await rig.Restart();
        Assert.True((await rig.Hal.OpenGroupAsync("lost", rig.Until)).Done);
    }

    [Fact]
    public async Task A_numeric_group_can_end_without_touching_the_tree_with_that_sequence()
    {
        await using var rig = await Rig.Open();
        var program = (await rig.Hal.StartAsync(Stub, ["echo"], "/work", NoVariables, default, rig.Until)).Value!;
        using var streams = program.Streams!;
        Assert.Equal(Fault.BadName, (await rig.Hal.EndGroupAsync(program.Tree, rig.Until)).Fault);
        Assert.Equal(Fault.BadName, (await rig.Hal.OpenGroupAsync(program.Tree, rig.Until)).Fault);
        var group = $"{GeneratedBy(program.Tree)}";
        await rig.Group(group);
        Assert.True((await rig.Hal.EndGroupAsync(group, rig.Until)).Done);
        await Echoes(streams, "still");
    }

    [Fact]
    public async Task No_group_takes_a_name_hal_gives_even_before_the_resource_exists()
    {
        await using var rig = await Rig.Open();
        foreach (var name in new[] { "~1", "a/~1", "a/b" })
        {
            Assert.Equal(Fault.BadName, (await rig.Hal.OpenGroupAsync(name, rig.Until)).Fault);
            Assert.Equal(Fault.BadName, (await rig.Hal.EndGroupAsync(name, rig.Until)).Fault);
        }
    }

    [Fact]
    public async Task An_end_cannot_overtake_the_open_on_its_own_name()
    {
        await using var rig = await Rig.Open(many: 2, around: p => new Loose(p) { HoldOpen = true });
        var loose = rig.Loose;
        var open = rig.Hal.OpenGroupAsync("launch", rig.Until);
        await loose.Began.WaitAsync(Patience.Token);
        var taken = rig.Store.Taken(HalProtocol.EndGroup);
        var end = rig.Hal.EndGroupAsync("launch", rig.Until);
        try
        {
            await taken;
            Assert.False(end.IsCompleted);
        }
        finally { loose.LetGo(); }
        Assert.True((await open.WaitAsync(Patience.Token)).Done);
        Assert.True((await end.WaitAsync(Patience.Token)).Done);
        var record = rig.Record();
        int Answer(string kind)
        {
            var request = record.FindIndex(m => m.Kind == kind) + 1;
            return record.FindIndex(m => m.Kind == HalProtocol.Done && m.Re == request);
        }
        Assert.InRange(Answer(HalProtocol.OpenGroup), 0, Answer(HalProtocol.EndGroup) - 1);
        Assert.Equal(Fault.NotFound, await rig.StartIn("launch"));
    }

    [Theory]
    [InlineData("consumer")]
    [InlineData("open")]
    [InlineData("end")]
    public async Task A_failed_disposal_keeps_the_name_through_a_sweep_or_withdrawal(string cause)
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var attempts = 0;
        await using var rig = await Rig.Open(around: p => new Loose(p)
        {
            HoldOpen = cause == "open",
            Releasing = async () =>
            {
                if (Interlocked.Increment(ref attempts) != 1) return;
                if (cause == "end") { entered.SetResult(); await resume.Task.WaitAsync(Patience.Token); }
                throw new IOException("release failed");
            },
        });
        var loose = rig.Loose;
        var caller = await rig.Caller("opener");
        using var cancel = new CancellationTokenSource();
        var open = caller.Hal.OpenGroupAsync("launch", rig.Until, cancel: cancel.Token);
        if (cause != "open") Assert.True((await open.WaitAsync(Patience.Token)).Done);
        if (cause == "consumer")
        {
            var swept = rig.Store.Until(c => c.Untaken.Exists(t => t.Group == HalService.Ends));
            await rig.End(caller.Id);
            await swept;
        }
        else
        {
            async Task<CallResult> Answer() => cause == "end"
                ? await caller.Hal.EndGroupAsync("launch", rig.Until, cancel.Token) : await open;
            var pending = Answer();
            try
            {
                var held = cause == "open" ? loose.Began : entered.Task;
                Assert.Same(held, await Task.WhenAny(held, pending).WaitAsync(Patience.Token));
                cancel.Cancel();
                Assert.Equal(Fault.Ended, (await pending.WaitAsync(Patience.Token)).Fault);
            }
            finally { loose.LetGo(); resume.SetResult(); }
        }
        Assert.Equal(Fault.Taken, (await rig.Hal.OpenGroupAsync("launch", rig.Until)).Fault);
        Assert.True((await rig.Hal.EndGroupAsync("launch", rig.Until)).Done);
        Assert.Equal(2, attempts);
    }

    [Fact]
    public async Task Shutdown_reports_a_group_it_cannot_drain()
    {
        await using var rig = await Rig.Open(around: p => new Loose(p) { Releasing = () => throw new IOException("release failed") });
        Assert.True((await rig.Hal.OpenGroupAsync("launch", rig.Until)).Done);
        await Assert.ThrowsAsync<IOException>(rig.StopHal);
    }

    [Fact]
    public async Task The_group_end_counts_release_against_the_service_clock()
    {
        FakeClock? clock = null;
        await using var rig = await Rig.Open(around: processes => new Loose(processes)
        {
            Releasing = () =>
            {
                if (clock is not null) clock.Now += GroupDeadline.Span;
                clock = null;
                return Task.CompletedTask;
            },
        });
        clock = rig.Clock;
        Assert.True((await rig.Hal.OpenGroupAsync("launch", rig.Until)).Done);
        Assert.Equal(Fault.Other, (await rig.Hal.EndGroupAsync("launch", rig.Until).WaitAsync(Patience.Token)).Fault);
    }

    [Fact]
    public async Task A_failed_group_end_keeps_its_name_for_another_end_but_refuses_new_starts()
    {
        await using var rig = await Rig.Open(around: processes =>
        {
            ((FakeProcesses)processes).Register(Stub, (io, killed) =>
            {
                killed.Register(() => throw new IOException("kill failed"));
                return Behaviour.Run(io, killed);
            });
            return processes;
        });
        var hal = rig.Hal;
        var group = await rig.Group("launch");
        using var streams = (await hal.StartAsync(Stub, ["print ready; hang"], "/work", NoVariables, default, rig.Until, group: group)).Value!.Streams!;
        Assert.Equal("ready", await Line(streams.Output));
        Assert.Equal(Fault.Other, (await hal.EndGroupAsync(group, rig.Until).WaitAsync(Patience.Token)).Fault);
        var late = await hal.StartAsync(Stub, ["exit 0"], "/work", NoVariables, default, rig.Until, group: group).WaitAsync(Patience.Token);
        var retry = await hal.EndGroupAsync(group, rig.Until).WaitAsync(Patience.Token);
        Assert.Equal((Fault.GroupEnded, null), (late.Fault, retry.Fault));
        Assert.True((await hal.EndGroupAsync(group, rig.Until)).Done);
        Assert.Equal(Fault.Taken, (await hal.OpenGroupAsync(group, rig.Until)).Fault);
    }

    [Fact]
    public async Task A_consumer_that_ends_ends_its_trees_and_groups_with_all_in_them_and_anothers_elsewhere_run_on()
    {
        await using var rig = await Rig.Open();
        var (a, b) = (await rig.Caller("a"), await rig.Caller("b"));
        var alone = (await a.Hal.StartAsync(Stub, ["hang"], "/work", NoVariables, default, rig.Until, tell: rig.CallerId)).Value!;
        var group = await rig.Group("launch", a.Hal);
        var inGroup = (await a.Hal.StartAsync(Stub, ["hang"], "/work", NoVariables, default, rig.Until, group: group, tell: rig.CallerId)).Value!;
        var theirs = (await b.Hal.StartAsync(Stub, ["hang"], "/work", NoVariables, default, rig.Until, group: group, tell: rig.CallerId)).Value!;
        using var other = (await b.Hal.StartAsync(Stub, ["echo"], "/work", NoVariables, default, rig.Until)).Value!.Streams!;
        var swept = rig.Store.Until(c => c.Untaken.Exists(t => t.Group == HalService.Ends));
        await rig.End(a.Id);
        Message[] ended = [await rig.Told(), await rig.Told(), await rig.Told()];
        Assert.Equal(new Dictionary<string, double?> { [alone.Tree] = a.Id, [inGroup.Tree] = a.Id, [theirs.Tree] = b.Id },
            ended.ToDictionary(m => Text(m, HalProtocol.AttrNames.Tree)!, m => Number(m, HalProtocol.AttrNames.For)));   // another's program in its group too
        Assert.All(ended, m => Assert.Equal("Killed", Text(m, HalProtocol.AttrNames.End)));
        await swept;
        Assert.Equal(Fault.NotFound, await rig.StartIn(group));   // its group left with it
        await Echoes(other, "still");
    }

    [Fact]
    public async Task A_start_withdrawn_while_its_platform_call_runs_holds_the_one_place_for_programs_until_answered_and_leaves_nothing_running()
    {
        await using var rig = await Rig.Open(around: processes => new Loose(processes, hold: true));   // one act at once
        var loose = rig.Loose;
        using var withdraw = new CancellationTokenSource();
        var start = rig.Hal.StartAsync(Stub, ["hang"], "/work", NoVariables, default, rig.Until, cancel: withdraw.Token);
        await loose.Began.WaitAsync(Patience.Token);
        withdraw.Cancel();
        Assert.Equal(Fault.Ended, (await start.WaitAsync(Patience.Token)).Fault);
        var deadline = rig.Clock.Now.AddSeconds(30);
        var waiting = rig.Hal.EnvironmentAsync(deadline);
        await Task.WhenAny(waiting, rig.Clock.UntilWaiting(deadline, Patience.Token));
        rig.Clock.Now = deadline;
        var second = await waiting.WaitAsync(Patience.Token);
        loose.LetGo();
        Assert.Equal(Fault.TimedOut, second.Fault);   // the start held the one place until Hal answered it: no second program act was handed to Hal
        Assert.Equal(ExitKind.Killed, (await (await loose.Next()).Exited.WaitAsync(Patience.Token)).Kind);
        Assert.True((await rig.Hal.EnvironmentAsync(rig.Until)).Done);   // read once the start's turn has finished
        var record = rig.Record();
        var tree = record.FindIndex(m => m.Kind == HalProtocol.Start) + 1;   // a tree in no group is named by its start
        Assert.DoesNotContain(record, m => m.Kind == HalProtocol.ProcEnded && m.Re == tree);
    }

    [Fact]
    public async Task A_group_end_waits_for_a_withdrawn_start_through_its_rejected_reply()
    {
        await using var rig = await Rig.Open(many: 2, around: processes => new Loose(processes, hold: true));
        var loose = rig.Loose;
        var hal = rig.Hal;
        var group = await rig.Group("launch");
        using var withdraw = new CancellationTokenSource();
        var start = hal.StartAsync(Stub, ["hang"], "/work", NoVariables, default, rig.Until, group: group, cancel: withdraw.Token);
        Task<CallResult<GroupUsage>> end;
        try
        {
            await loose.Began.WaitAsync(Patience.Token);
            withdraw.Cancel();
            Assert.Equal(Fault.Ended, (await start.WaitAsync(Patience.Token)).Fault);
            var taken = rig.Store.Taken(HalProtocol.EndGroup);
            end = hal.EndGroupAsync(group, rig.Until);
            await taken;
            Assert.False(end.IsCompleted);
        }
        finally { loose.LetGo(); }

        var tree = await loose.Next();
        Assert.True((await end.WaitAsync(Patience.Token)).Done);
        Assert.True(tree.Exited.IsCompleted);
        Assert.Equal(ExitKind.Killed, (await tree.Exited.WaitAsync(Patience.Token)).Kind);
        var record = rig.Record();
        var seq = record.FindIndex(m => m.Kind == HalProtocol.Start) + 1;
        var ending = record.FindIndex(m => m.Kind == HalProtocol.EndGroup) + 1;
        var rejected = record.FindIndex(m => m.Kind == HalProtocol.Done && m.Re == seq && m.About is null);
        Assert.InRange(rejected, 0, record.FindIndex(m => m.Kind == HalProtocol.Done && m.Re == ending) - 1);
        await rig.StopHal();
        Assert.DoesNotContain(rig.Record(), m => m.Kind == HalProtocol.ProcEnded && m.Re == seq);
    }

    [Fact]
    public async Task A_rejected_tree_that_cannot_exit_fails_the_overlapping_end_and_allows_a_retry()
    {
        var exit = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var releasing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var rig = await Rig.Open(many: 2, around: processes =>
        {
            ((FakeProcesses)processes).Register(Stub, (_, _) => exit.Task.WaitAsync(Patience.Token));
            return new Loose(processes, hold: true)
            {
                Releasing = () => { releasing.TrySetResult(); return Task.CompletedTask; },
            };
        });
        var loose = rig.Loose;
        var group = await rig.Group("launch");
        using var withdraw = new CancellationTokenSource();
        var start = rig.Hal.StartAsync(Stub, [], "/work", NoVariables, default, rig.Until, group, cancel: withdraw.Token);
        try
        {
            await loose.Began.WaitAsync(Patience.Token);
            withdraw.Cancel();
            Assert.Equal(Fault.Ended, (await start.WaitAsync(Patience.Token)).Fault);
            var end = rig.Hal.EndGroupAsync(group, rig.Until);
            loose.LetGo();
            await releasing.Task.WaitAsync(Patience.Token);
            await rig.Clock.UntilWaiting(rig.Clock.Now + GroupDeadline.Span, Patience.Token);
            rig.Clock.Now += GroupDeadline.Span;
            Assert.Equal(Fault.Other, (await end.WaitAsync(Patience.Token)).Fault);
        }
        finally { exit.TrySetResult(0); }
        Assert.True((await rig.Hal.EndGroupAsync(group, rig.Until).WaitAsync(Patience.Token)).Done);
    }

    [Fact]
    public async Task An_act_taken_when_hals_handle_is_disposed_is_interrupted_and_a_starts_tree_is_released()
    {
        var held = await Held.Over("/a.txt");
        await using var rig = await Rig.Open(held, many: 2, around: processes => new Loose(processes, hold: true));
        var loose = rig.Loose;
        var delete = rig.Hal.DeleteAsync("/a.txt", rig.Until);
        var start = rig.Hal.StartAsync(Stub, ["hang"], "/work", NoVariables, default, rig.Until);
        var deleting = await held.Next();
        await loose.Began.WaitAsync(Patience.Token);
        await rig.HalHandle.DisposeAsync();
        Assert.Equal(Fault.Interrupted, (await delete.WaitAsync(Patience.Token)).Fault);   // each may have started: no one else takes it
        Assert.Equal(Fault.Interrupted, (await start.WaitAsync(Patience.Token)).Fault);
        var fired = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using (deleting.Token.Register(() => fired.TrySetResult())) await fired.Task.WaitAsync(Patience.Token);   // the handle detached: each take's token fired
        deleting.LetGo();
        loose.LetGo();
        Assert.Equal(ExitKind.Killed, (await (await loose.Next()).Exited.WaitAsync(Patience.Token)).Kind);   // its reply refused, its streams disposed
    }

    [Fact]
    public async Task A_program_whose_streams_its_caller_lets_go_ends()
    {
        await using var rig = await Rig.Open();
        var started = (await rig.Hal.StartAsync(Stub, ["hang"], "/work", NoVariables, default, rig.Until)).Value!;
        rig.Store.FailOnce(HalProtocol.ProcEnded, new IOException("temporarily busy"));
        started.Streams!.Dispose();
        var retry = rig.Clock.Now + TimeSpan.FromMilliseconds(100);
        await rig.Clock.UntilWaiting(retry, Patience.Token);
        rig.Clock.Now = retry;
        var ended = await rig.Told();
        Assert.Equal((HalProtocol.ProcEnded, started.Tree, "Killed"), (ended.Kind, Text(ended, HalProtocol.AttrNames.Tree), Text(ended, HalProtocol.AttrNames.End)));
    }

    [Theory]
    [InlineData("group")]
    [InlineData("streams")]
    [InlineData("starter")]
    [InlineData("hal")]
    public async Task Whoever_ends_a_program_it_is_asked_before_it_is_killed(string by)
    {
        await using var rig = await Rig.Open(around: processes => new Loose(processes));
        var starter = await rig.Caller("starter");
        var group = await rig.Group("launch", starter.Hal);
        var program = (await starter.Hal.StartAsync(Stub, ["onbreak 42; print ready; hang"], "/work", NoVariables, ProgramGrace.WhenAsked, rig.Until, group: group)).Value!;
        Assert.Equal("ready", await Line(program.Streams!.Output));
        var tree = await rig.Loose.Next();
        await (by switch
        {
            "group" => rig.Hal.EndGroupAsync(group, rig.Until),
            "streams" => Task.Run(program.Streams.Dispose),
            "starter" => rig.End(starter.Id),
            _ => rig.StopHal(),
        }).WaitAsync(Patience.Token);
        Assert.Equal(new Exit(ExitKind.Stopped, 42), await tree.Exited.WaitAsync(Patience.Token));
    }

    [Fact]
    public async Task A_name_a_system_allows_is_read_through_a_lease()
    {
        await using var rig = await Rig.Open();
        foreach (var name in new[] { "a:b", "c\\d" })
        {
            await rig.Files.WriteWholeAsync(FilePath.Parse($"/work/{name}"), Encoding.UTF8.GetBytes(name));
            using var lease = (await rig.Hal.OpenLeaseAsync("/work", rig.Until)).Value!;
            Assert.Equal(name, Encoding.UTF8.GetString((await lease.ReadAsync(name))!));
        }
    }

    [Fact]
    public async Task Once_hals_reads_end_nothing_it_started_runs_no_watch_is_held_and_every_lease_refuses()
    {
        await using var rig = await Rig.Open(around: processes => new Loose(processes));
        var loose = rig.Loose;
        var hal = rig.Hal;
        var group = await rig.Group("launch");
        using var inGroup = (await hal.StartAsync(Stub, ["hang"], "/work", NoVariables, default, rig.Until, group: group)).Value!.Streams!;
        using var alone = (await hal.StartAsync(Stub, ["hang"], "/work", NoVariables, default, rig.Until)).Value!.Streams!;
        using var lease = (await hal.OpenLeaseAsync("/work", rig.Until)).Value!;
        using var watch = (await hal.WatchAsync("/work", 4, rig.Until)).Value!;
        ITree[] trees = [await loose.Next(), await loose.Next()];
        await rig.StopHal();
        Assert.All(await Task.WhenAll(trees.Select(t => t.Exited)).WaitAsync(Patience.Token), exit => Assert.Equal(ExitKind.Killed, exit.Kind));
        Assert.Equal(Fault.Ended, await Refusal(() => lease.StatAsync("").AsTask()));
        Assert.Empty(await watch.ToListAsync(Patience.Token));
        Assert.DoesNotContain(rig.Record(), m => m.Kind is HalProtocol.LeaseEnded or HalProtocol.WatchEnded);   // the stop tells no end
    }

    [Fact]
    public async Task A_stop_during_a_let_go_waits_for_its_release()
    {
        var held = new Held(new MemoryFiles());
        await using var rig = await Rig.Open(held);
        (await rig.Hal.WatchAsync("/work", 4, rig.Until)).Value!.Dispose();
        var releasing = await held.Next();
        var stopped = rig.StopHal();
        await rig.Caller("after");   // a turn of the kernel's after Hal's handle detached: a stop that waits for nothing has returned
        Assert.False(stopped.IsCompleted);
        releasing.LetGo();
        await stopped;
    }

    static async Task<Fault> Refusal(Func<Task> use) => (await Assert.ThrowsAsync<HalFault>(use)).Fault;

    /// <summary>Each end given is told once: the record holds one event of its kind naming it, read once a stat Hal reads after every earlier act has
    /// finished, their events sent (one place).</summary>
    static async Task ToldOnce(Rig rig, params (string Kind, string Name)[] ends)
    {
        Assert.True((await rig.Hal.StatAsync("/", rig.Until)).Done);
        var record = rig.Record();
        foreach (var (kind, name) in ends) Assert.Single(record, m => m.Kind == kind && m.Subject == name);
    }

    [Fact]
    public async Task A_lease_reads_lists_and_with_write_writes_many_files_and_the_record_gains_its_opens_rows_only()
    {
        await using var rig = await Rig.Open();
        using var lease = (await rig.Hal.OpenLeaseAsync("/store", rig.Until, write: true)).Value!;   // a first run: the folder is not there yet
        await lease.CreateFolderAsync("sub");
        foreach (var name in new[] { "a.txt", "sub/b.txt" }) await lease.WriteWholeAsync(name, Encoding.UTF8.GetBytes(name));
        Assert.Equal("sub/b.txt", Encoding.UTF8.GetString((await lease.ReadAsync("sub/b.txt"))!));
        Assert.Equal(["a.txt", "sub"], (await lease.ListAsync()).Select(e => e.Path).Order());
        Assert.Equal(Fault.BadName, await Refusal(() => lease.ReadAsync("../x").AsTask()));
        using var looks = (await rig.Hal.OpenLeaseAsync("/store", rig.Until)).Value!;
        var a = (await looks.StatAsync("a.txt"))!;
        Assert.Equal((false, 5L), (a.Folder, a.Length));
        Assert.Equal(Fault.Denied, await Refusal(() => looks.WriteWholeAsync("c.txt", new byte[] { 1 }).AsTask()));

        var record = rig.Record();
        Assert.Equal(2, record.Count(m => m.Kind == HalProtocol.OpenLease));
        Assert.All(record, m => Assert.DoesNotContain("/store/", m.Subject + m.Body + m.Text + m.Attrs.ToJson()));   // no use is a row
    }

    [Fact]
    public async Task A_repository_is_used_through_its_lease_and_one_the_platform_does_not_read_is_answered_without_a_lease()
    {
        await using var rig = await Rig.Open(repositories: new FakeRepositories());
        using var looks = (await rig.Hal.OpenRepositoryAsync("/work", rig.Until)).Value!;
        Assert.Equal("of HEAD", await looks.TreeAsync("HEAD", default));
        Assert.Equal(Fault.Denied, await Refusal(() => looks.AddBlobAsync(new byte[] { 1, 2 }, default).AsTask()));
        using var adds = (await rig.Hal.OpenRepositoryAsync("/work", rig.Until, write: true)).Value!;
        Assert.Equal("2 bytes", await adds.AddBlobAsync(new byte[] { 1, 2 }, default));
        // The caller asks Git instead.
        Assert.Equal(Fault.Other, await Refusal(() => adds.TreeAsync("missing", default).AsTask()));
        var unread = await rig.Hal.OpenRepositoryAsync("/tables", rig.Until);
        Assert.Equal((true, null), (unread.Done, unread.Value));

        var record = rig.Record();
        Assert.Equal(3, record.Count(m => m.Kind == HalProtocol.OpenRepository));
        Assert.Contains(record, m => m.Text?.Contains("references in tables") == true || m.Body.Contains("references in tables"));
        Assert.All(record, m => Assert.DoesNotContain("HEAD", m.Subject + m.Body + m.Text + m.Attrs.ToJson()));   // no use is a row
        looks.Dispose();
        await rig.Turn();
        Assert.Equal(Fault.Ended, await Refusal(() => looks.TreeAsync("HEAD", default).AsTask()));
        await rig.Policy("deny", new Condition(0, Effect.Deny, new Match(HalProtocol.OpenRepository, [])));
        Assert.Equal(Fault.Refused, (await rig.Hal.OpenRepositoryAsync("/work", rig.Until)).Fault);
        await rig.StopHal();
        Assert.Equal(Fault.Ended, await Refusal(() => adds.TreeAsync("HEAD", default).AsTask()));
    }

    sealed class FakeRepositories : IRepositories
    {
        public IRepository Open(FilePath folder)
        {
            if (folder.Text == "/tables") throw new NotSupportedException("references in tables");
            return DispatchProxy.Create<IRepository, Answers>();
        }

        public class Answers : DispatchProxy
        {
            protected override object? Invoke(MethodInfo? call, object?[]? args) => (call!.Name, args![0]) switch
            {
                (nameof(IRepository.Tree), "missing") => throw new InvalidDataException("nothing there"),
                (nameof(IRepository.Tree), var revision) => $"of {revision}",
                (nameof(IRepository.AddBlob), ReadOnlyMemory<byte> content) => $"{content.Length} bytes",
                _ => throw new NotSupportedException(call.Name),
            };
        }
    }

    [Fact]
    public async Task A_watchs_changes_reach_its_reader_with_no_row_each_past_most_as_one_rescan_and_its_folder_deleted_tells_failed()
    {
        await using var rig = await Rig.Open();
        using var watch = (await rig.Hal.WatchAsync("/work", 2, rig.Until)).Value!;
        await using var changes = watch.GetAsyncEnumerator(Patience.Token);
        async Task<FolderChange> Next() => await changes.MoveNextAsync() ? changes.Current : throw new InvalidOperationException("the watch ended");
        await rig.Files.WriteWholeAsync(FilePath.Parse("/work/a.txt"), new byte[] { 1 });
        Assert.Equal(new FolderChange("a.txt", false), await Next());   // under the watched folder, as a lease's paths are
        foreach (var name in new[] { "b", "c", "d" }) await rig.Files.WriteWholeAsync(FilePath.Parse($"/work/{name}.txt"), new byte[] { 1 });   // three untaken
        Assert.Equal(new FolderChange("", true), await Next());
        await rig.Files.DeleteAsync(FilePath.Parse("/work"), tree: true);
        Assert.False(await changes.MoveNextAsync());   // the reader meets the end

        var ended = await rig.Told();
        Assert.Equal((HalProtocol.WatchEnded, watch.Name, "Failed", GeneratedBy(watch.Name), (double?)rig.CallerId),
            (ended.Kind, Text(ended, HalProtocol.AttrNames.Watch), Text(ended, HalProtocol.AttrNames.End), ended.Re, Number(ended, HalProtocol.AttrNames.For)));
        Assert.Contains("/work", ended.Text);   // the platform's reason
        Assert.All(rig.Record(), m => Assert.DoesNotContain("/work/", m.Subject + m.Body + m.Text + m.Attrs.ToJson()));
        await ToldOnce(rig, (HalProtocol.WatchEnded, watch.Name));
    }

    sealed class Slow(IFiles inner) : FilesThrough(inner)
    {
        public Channel<TaskCompletionSource> Opened { get; } = Channel.CreateUnbounded<TaskCompletionSource>();

        public override IWatch Watch(FilePath folder, int most)
        {
            var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            Opened.Writer.TryWrite(ready);
            return new Waiting(base.Watch(folder, most), ready.Task);
        }

        sealed class Waiting(IWatch watch, Task ready) : IWatch
        {
            public ChannelReader<Change> Changes => watch.Changes;
            public Task Ready => ready;
            public ValueTask DisposeAsync() => watch.DisposeAsync();
        }
    }

    [Fact]
    public async Task A_watch_a_system_takes_its_time_over_holds_up_no_other_act_and_says_when_it_is_ready_or_why_it_never_will_be()
    {
        var files = new Slow(new MemoryFiles());
        await using var rig = await Rig.Open(files);   // one act at a time
        using var watch = (await rig.Hal.WatchAsync("/work", 4, rig.Until)).Value!;
        using var refused = (await rig.Hal.WatchAsync("/work", 4, rig.Until)).Value!;
        Assert.NotNull((await rig.Hal.StatAsync("/work", rig.Until)).Value);
        Assert.False(watch.Ready.IsCompleted || refused.Ready.IsCompleted);

        (await files.Opened.Reader.ReadAsync(Patience.Token)).SetResult();
        await watch.Ready.WaitAsync(Patience.Token);
        (await files.Opened.Reader.ReadAsync(Patience.Token)).SetException(new FileFault(FileFaultKind.Denied, FilePath.Parse("/work"), "'/work' is closed"));
        Assert.Equal(Fault.Denied, await Refusal(() => refused.Ready.WaitAsync(Patience.Token)));
        var ended = await rig.Told();
        Assert.Equal((HalProtocol.WatchEnded, refused.Name, "Failed", "'/work' is closed"),
            (ended.Kind, Text(ended, HalProtocol.AttrNames.Watch), Text(ended, HalProtocol.AttrNames.End), ended.Text));
    }

    [Fact]
    public async Task Letting_go_tells_let_go_caused_by_the_open_then_the_lease_refuses_and_the_watchs_stream_completes()
    {
        await using var rig = await Rig.Open();
        var lease = (await rig.Hal.OpenLeaseAsync("/work", rig.Until)).Value!;
        var watch = (await rig.Hal.WatchAsync("/work", 4, rig.Until)).Value!;
        lease.Dispose();
        watch.Dispose();
        Message[] told = [await rig.Told(), await rig.Told()];
        Assert.Equal(new Dictionary<string, (string, string?, long?)>
            {
                [lease.Name] = (HalProtocol.LeaseEnded, "LetGo", GeneratedBy(lease.Name)), [watch.Name] = (HalProtocol.WatchEnded, "LetGo", GeneratedBy(watch.Name)),
            },
            told.ToDictionary(m => (Text(m, HalProtocol.AttrNames.Lease) ?? Text(m, HalProtocol.AttrNames.Watch))!, m => (m.Kind, Text(m, HalProtocol.AttrNames.End), m.Re)));
        Assert.Equal(Fault.Ended, await Refusal(() => lease.StatAsync("").AsTask()));
        Assert.Empty(await watch.ToListAsync(Patience.Token));
        await ToldOnce(rig, (HalProtocol.LeaseEnded, lease.Name), (HalProtocol.WatchEnded, watch.Name));
    }

    [Fact]
    public async Task A_consumers_end_ends_its_lease_and_watch_told_holder_ended_and_anothers_go_on()
    {
        await using var rig = await Rig.Open();
        var (a, b) = (await rig.Caller("a"), await rig.Caller("b"));
        var lease = (await a.Hal.OpenLeaseAsync("/work", rig.Until)).Value!;
        var watch = (await a.Hal.WatchAsync("/work", 4, rig.Until)).Value!;
        using var theirs = (await b.Hal.OpenLeaseAsync("/work", rig.Until)).Value!;
        using var theirWatch = (await b.Hal.WatchAsync("/work", 4, rig.Until)).Value!;
        var swept = rig.Store.Until(c => c.Untaken.Exists(t => t.Group == HalService.Ends));
        await rig.End(a.Id);
        await swept;
        Assert.Equal(new (string, string?, double?)[] { (HalProtocol.LeaseEnded, "HolderEnded", a.Id), (HalProtocol.WatchEnded, "HolderEnded", a.Id) },
            rig.Record().Where(m => m.Kind is HalProtocol.LeaseEnded or HalProtocol.WatchEnded)
                .Select(m => (m.Kind, Text(m, HalProtocol.AttrNames.End), Number(m, HalProtocol.AttrNames.For))).Order());
        Assert.Equal(Fault.Ended, await Refusal(() => lease.StatAsync("").AsTask()));
        Assert.Empty(await watch.ToListAsync(Patience.Token));

        Assert.NotNull(await theirs.StatAsync(""));
        await rig.Files.WriteWholeAsync(FilePath.Parse("/work/a.txt"), new byte[] { 1 });
        await using var changes = theirWatch.GetAsyncEnumerator(Patience.Token);
        Assert.True(await changes.MoveNextAsync());
        await ToldOnce(rig, (HalProtocol.LeaseEnded, lease.Name), (HalProtocol.WatchEnded, watch.Name));
    }

    [Fact]
    public async Task After_a_restart_a_taken_delete_is_interrupted_an_untaken_one_ends_with_its_maker_and_never_runs_and_the_old_tree_is_gone()
    {
        var held = await Held.Over("/a.txt", "/b.txt");
        await using var rig = await Rig.Open(held, around: processes => new Loose(processes));   // the first run's stand-in alone
        var loose = rig.Loose;
        var started = (await rig.Hal.StartAsync(Stub, ["hang"], "/work", NoVariables, default, rig.Until)).Value!;
        using var streams = started.Streams!;
        var tree = await loose.Next();
        var first = rig.Hal.DeleteAsync("/a.txt", rig.Until);
        Assert.Equal("/a.txt", (await held.Next()).Path.Text);   // taken: the platform holds it
        var asked = rig.Store.Until(c => c.Messages.Exists(m => m.Message.Subject == "/b.txt"));
        var second = rig.Hal.DeleteAsync("/b.txt", rig.Until);
        await asked;   // written, and unread while the one place is held
        await rig.Restart();
        Assert.All(await Task.WhenAll(first, second).WaitAsync(Patience.Token), r => Assert.Equal(Fault.Interrupted, r.Fault));   // a call is its run's
        Assert.True((await rig.Hal.StatAsync("/", rig.Until)).Done);   // read by the new run's Hal after what waited for it
        Assert.Equal(ExitKind.Killed, (await tree.Exited.WaitAsync(Patience.Token)).Kind);   // and the old tree is gone from the original stand-in too

        var record = rig.Record();
        long Asked(string path) => record.FindIndex(m => m.Kind == HalProtocol.Delete && m.Subject == path) + 1;
        Assert.Equal(Asked("/a.txt"), record.Single(m => m.Kind == Kinds.Interrupted && m.About is not null).Re);   // taken: interrupted, never handed out again
        Assert.DoesNotContain(record, m => m.Re == Asked("/b.txt") && m.Kind is HalProtocol.Done or HalProtocol.Fault);   // untaken: it ended with its maker and never ran
        Assert.False(held.Started.TryRead(out _));   // the platform saw the first once and the second never
        var start = GeneratedBy(started.Tree);
        Assert.InRange(record.FindLastIndex(m => m.Kind == Kinds.Opened), record.FindIndex(m => m.Kind == HalProtocol.Done && m.Re == start) + 1, record.Count);
        Assert.DoesNotContain(record, m => m.Kind == HalProtocol.ProcEnded && m.Re == start);   // done before the run's start and never ended: cut
    }

    [Fact]
    public async Task Each_act_writes_the_rows_and_commits_note_38_gives_and_a_mix_the_sum_of_their_rows_leaving_its_three_queues_empty()
    {
        await using var rig = await Rig.Open(many: 8);
        var (hal, gone) = (rig.Hal, await rig.Caller("gone"));
        async Task<(int Rows, int Commits)> Cost(Func<Task> act)
        {
            var before = rig.Store.Count;
            await act();
            var after = rig.Store.Count;
            return (after.Rows - before.Rows, after.Commits - before.Commits);
        }
        async Task Started()
        {
            using var program = (await hal.StartAsync(Stub, ["readline; exit 0"], "/work", NoVariables, default, rig.Until)).Value!.Streams!;
            await Echoes(program, "last");
            await rig.Told();   // its end
        }
        async Task LetGo(Func<Task<IDisposable>> open)
        {
            (await open()).Dispose();
            await rig.Told();   // its end
        }
        var each = new Dictionary<string, (int Rows, int Commits)>
        {
            ["stat"] = await Cost(() => hal.StatAsync("/work", rig.Until)),
            ["folder"] = await Cost(() => hal.CreateFolderAsync("/work/a", rig.Until)),
            ["start"] = await Cost(Started),
            ["lease"] = await Cost(() => LetGo(async () => (await hal.OpenLeaseAsync("/work", rig.Until)).Value!)),
            ["watch"] = await Cost(() => LetGo(async () => (await hal.WatchAsync("/work", 1, rig.Until)).Value!)),
            ["end"] = await Cost(async () =>
            {
                var read = rig.Store.Until(c => c.Untaken.Exists(t => t.Group == HalService.Ends));
                await rig.End(gone.Id);
                await read;   // Hal took it and acknowledged it
            }),
        };
        Assert.Equal(new Dictionary<string, (int, int)>
        {
            ["stat"] = (6, 3), ["folder"] = (6, 3), ["start"] = (8, 4), ["lease"] = (8, 4), ["watch"] = (8, 4), ["end"] = (4, 3),
        }, each);

        var mix = await Cost(() =>
        {
            Task[] acts = [.. Enumerable.Range(0, 100).Select(i => hal.StatAsync($"/work/{i}", rig.Until)),
                .. Enumerable.Range(0, 10).Select(i => hal.CreateFolderAsync($"/work/f{i}", rig.Until)), Started()];
            return Task.WhenAll(acts).WaitAsync(Patience.Token);
        });
        Assert.Equal(100 * each["stat"].Rows + 10 * each["folder"].Rows + each["start"].Rows, mix.Rows);   // the sum of its acts: nothing grows with a session
        var left = rig.Store.Load();
        Assert.Equal((0, 0, 0), (left.Requests.Count, left.Takes.Count + left.Rows.Count, left.Waiting.Count));   // the open's three queues: requests, takes and what was given back, waiting
    }

    /// <summary>The files, holding each delete as it starts until the test lets it go or its token fires, and each watch's release until the test lets it
    /// go, each hold counting those held beside it.</summary>
    sealed class Held(MemoryFiles inner) : FilesThrough(inner)
    {
        readonly Channel<Hold> started = Channel.CreateUnbounded<Hold>();

        /// <summary>Over files already there.</summary>
        public static async Task<Held> Over(params string[] paths)
        {
            var files = new MemoryFiles();
            foreach (var path in paths)
            {
                await files.CreateFolderAsync(FilePath.Parse(path[..Math.Max(1, path.LastIndexOf('/'))]));
                await files.WriteWholeAsync(FilePath.Parse(path), new byte[] { 1 });
            }
            return new(files);
        }

        public ChannelReader<Hold> Started => started.Reader;

        public Task<Hold> Next() => started.Reader.ReadAsync(Patience.Token).AsTask();

        public override async ValueTask DeleteAsync(FilePath path, bool tree = false, CancellationToken ct = default, string? identity = null)
        {
            await Holding(path, tree, ct);
            await base.DeleteAsync(path, tree, ct, identity);
        }

        public override IWatch Watch(FilePath folder, int most) => new Releasing(base.Watch(folder, most), () => Holding(folder, false, CancellationToken.None));

        sealed class Releasing(IWatch watch, Func<Task> hold) : IWatch
        {
            public ChannelReader<Change> Changes => watch.Changes;

            public async ValueTask DisposeAsync()
            {
                await hold();
                await watch.DisposeAsync();
            }
        }

        int open;

        async Task Holding(FilePath path, bool tree, CancellationToken ct)
        {
            var hold = new Hold(path, tree, ct, Interlocked.Increment(ref open) - 1);
            try
            {
                started.Writer.TryWrite(hold);
                await hold.Gone.WaitAsync(ct);
            }
            finally { Interlocked.Decrement(ref open); }
        }
    }

    /// <summary>An act held as it starts, and how many others were held then.</summary>
    sealed record Hold(FilePath Path, bool Tree, CancellationToken Token, int Beside)
    {
        readonly TaskCompletionSource go = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Gone => go.Task.WaitAsync(Patience.Token);

        public void LetGo() => go.TrySetResult();
    }

    /// <summary>Hold the synchronous platform call before Hal can register its resource. Hand the test each started tree.</summary>
    sealed class Loose(IProcesses inner, bool hold = false) : IProcesses
    {
        readonly Channel<ITree> trees = Channel.CreateUnbounded<ITree>();
        readonly TaskCompletionSource began = new(TaskCreationOptions.RunContinuationsAsynchronously), go = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Func<StartSpec, bool> EndsFirst { get; init; } = _ => false;
        public bool HoldOpen { get; init; }
        public bool HoldMeasure { get; init; }   // the first reading alone
        int measured;
        public Func<Task>? Releasing { get; init; }

        public Task Began => began.Task;

        public void LetGo() => go.TrySetResult();

        void Pause()
        {
            began.TrySetResult();
            go.Task.Wait(Patience.Token);
        }

        public Task<ITree> Next() => trees.Reader.ReadAsync(Patience.Token).AsTask();

        public StartResult Start(StartSpec spec) => Start(inner.Start, spec);

        StartResult Start(Func<StartSpec, StartResult> place, StartSpec spec)
        {
            if (hold) Pause();
            var started = place(spec);
            if (started is StartResult.Started { Tree: var tree })
            {
                trees.Writer.TryWrite(tree);
                if (EndsFirst(spec)) tree.Exited.Wait(Patience.Token);
            }
            return started;
        }

        public IReadOnlyDictionary<string, string> RequiredEnvironment => inner.RequiredEnvironment;
        public StringComparison VariableNames => inner.VariableNames;

        public IGroup OpenGroup()
        {
            if (HoldOpen) Pause();
            return new Handing(inner.OpenGroup(), this);
        }

        /// <summary>A group as it is, handing the test each tree started in it.</summary>
        sealed class Handing(IGroup group, Loose owner) : IGroup
        {
            public StartResult Start(StartSpec spec) => owner.Start(group.Start, spec);

            public Usage Measure()
            {
                if (owner.HoldMeasure && Interlocked.Exchange(ref owner.measured, 1) == 0) owner.Pause();
                return group.Measure();
            }
            public async ValueTask DisposeAsync()
            {
                if (owner.Releasing is { } release) await release();
                await group.DisposeAsync();
            }
        }
    }

    /// <summary>The kernel on an in-memory record that counts what it writes, with the fake clock and the tests' lease, its one member the tester (`role`
    /// `tester`) holding every act, opened again on the same record by <see cref="Restart"/>; and in each run, a consumer for Hal, allowed to make and join its
    /// groups and to tell its events about anyone, the Hal service over the files and the processes stand-in (the stub registered as <see cref="Stub"/>, run
    /// in `/work`), opened with its groups and carrying out `many` acts at once unless the test reads its handle itself; and a caller allowed the file, group,
    /// program, lease and watch acts and to withdraw them, which reads only what Hal told it: the kernel answers its calls.</summary>
    sealed class Rig : IAsyncDisposable
    {
        static readonly Charter Charter = new([Attrs.None.With("role", "tester")],
            [new Condition(0, Effect.Allow, new Match("*", [new Test("consumer.role", Op.Eq, Value.Of("tester"))]))]);

        readonly List<(Handle Handle, Task Loop)> loops = [];
        Microkernel kernel;
        Handle asker = null!;
        Loose? wrapper;
        IRepositories? repositories;

        Rig(IFiles files)
        {
            Files = files;
            kernel = Microkernel.Open(Store, Clock, Charter, FakeClock.Retry, FakeClock.Lease);
            Tester = kernel.Attach(kernel.Members[0]);
        }

        /// <summary>What the person's own programs are started with, as the platform reads it.</summary>
        public IReadOnlyDictionary<string, string> Person { get; set; } = new Dictionary<string, string>();
        public FakeClock Clock { get; } = new();
        public FakeLoad Load { get; private set; } = null!;
        public Counted Store { get; } = new();
        public IFiles Files { get; }
        public Handle Tester { get; private set; }
        public HalClient Hal { get; private set; } = null!;
        public Handle HalHandle { get; private set; } = null!;
        public long CallerId => asker.Consumer;
        public DateTimeOffset Until => Clock.Now.AddHours(1);

        /// <summary>The wrapper this run's <c>around</c> made of the processes stand-in.</summary>
        public Loose Loose => wrapper ?? throw new InvalidOperationException("this run's processes are not wrapped");

        /// <summary><paramref name="around"/>, where given, wraps the processes stand-in the service is handed.</summary>
        public static async Task<Rig> Open(IFiles? files = null, bool serve = true, int many = 1, Func<IProcesses, IProcesses>? around = null,
            IRepositories? repositories = null)
        {
            var rig = new Rig(files ?? new MemoryFiles()) { repositories = repositories };
            await rig.Files.CreateFolderAsync(FilePath.Parse("/work"));
            await rig.Serve(serve, many, around);
            return rig;
        }

        /// <summary>This run's Hal and caller: Hal's consumer, its handle and its service over the files and a new processes stand-in, opened with its groups,
        /// and the caller's handle, each allowed what it does.</summary>
        async Task Serve(bool serve, int many, Func<IProcesses, IProcesses>? around)
        {
            var (hal, caller) = (await Make("hal"), await Make("caller"));
            static Condition[] Allow(params string[] kinds) => [.. kinds.Select(kind => new Condition(0, Effect.Allow, new Match(kind, [])))];
            await Policy("caller", Allow("file.*", "group.*", "proc.*", "lease.*", "watch.*", Kinds.Withdraw));
            await Policy("hal", Allow(HalProtocol.ProcEnded, HalProtocol.LeaseEnded, HalProtocol.WatchEnded, Kinds.GroupCreate, Kinds.GroupJoin));
            var memory = (MemoryFiles)(Files is FilesThrough through ? through.Inner : Files);
            var processes = new FakeProcesses(memory) { Clock = Clock, RequiredEnvironment = new Dictionary<string, string> { ["SystemRoot"] = "C:/work/Windows" } };
            processes.Register(Stub, Behaviour.Run);
            HalHandle = kernel.Attach(hal);
            Load = new(Clock);
            var platform = around?.Invoke(processes) ?? processes;
            var service = await HalService.OpenAsync(HalHandle, Files, platform, Load, many, FakeClock.Lease, Clock, repositories: repositories, person: () => Person);
            wrapper = platform as Loose;
            loops.Add((HalHandle, serve ? service.RunAsync() : Task.CompletedTask));
            asker = kernel.Attach(caller);
            Hal = new HalClient(asker);
            loops.Add((asker, Task.CompletedTask));
        }

        /// <summary>The kernel stops, leaving the record as a crash would, and opens again on it, which ends every consumer of the last run: the new run's
        /// tester, Hal and caller, and a new Hal service over the same files, which outlive a run. What the old service held went with it.</summary>
        public async Task Restart()
        {
            await kernel.DisposeAsync();
            foreach (var (_, loop) in loops) await loop.WaitAsync(Patience.Token);
            loops.Clear();
            kernel = Microkernel.Open(Store, Clock, Charter, FakeClock.Retry, FakeClock.Lease);
            Tester = kernel.Attach(kernel.Members[0]);
            await Serve(true, 1, null);
        }

        /// <summary>Another caller, allowed what the first is, reading only what it is told.</summary>
        public async Task<(long Id, HalClient Hal, Handle Handle)> Caller(string name)
        {
            var handle = kernel.Attach(await Make(name));
            loops.Add((handle, Task.CompletedTask));
            return (handle.Consumer, new HalClient(handle), handle);
        }

        /// <summary>The tester ends a consumer, as the kernel's verb does.</summary>
        public Task End(long consumer) => Verb(Kinds.ConsumerEnd, JsonSerializer.Serialize(new { consumer }));

        /// <summary>A turn of the kernel's: a note about the tester, stepped after everything asked before it.</summary>
        public Task<Sent> Turn() => Tester.SendAsync(new Message("note@1", "turn") { About = Tester.Consumer });

        /// <summary>Hal's handle is disposed, as it is when Daoris stops, and its service finishes.</summary>
        public async Task StopHal()
        {
            await HalHandle.DisposeAsync();
            try { await loops[0].Loop.WaitAsync(Patience.Token); }
            finally { if (loops[0].Loop.IsCompleted) loops[0] = (HalHandle, Task.CompletedTask); }
        }

        /// <summary>The next message Hal told the caller, or the handle given, acknowledged.</summary>
        public async Task<Message> Told(Handle? at = null)
        {
            var handle = at ?? asker;
            var read = await Next(handle);
            await handle.Acknowledge(read.Receipt);
            return read.Message.Message;
        }

        static async Task<Read> Next(Handle handle) => await handle.ReadAsync().WaitAsync(Patience.Token) ?? throw new InvalidOperationException("its reads ended");

        /// <summary>A group open under this name, the caller's or another's.</summary>
        public async Task<string> Group(string name, HalClient? by = null)
        {
            Assert.True((await (by ?? Hal).OpenGroupAsync(name, Until)).Done);
            return name;
        }

        /// <summary>What a start in this group comes to.</summary>
        public async Task<Fault?> StartIn(string group) => (await Hal.StartAsync(Stub, ["exit 0"], "/work", NoVariables, default, Until, group)).Fault;

        /// <summary>Sends an act as the caller, past its client, and returns the fault the service answered (none where it was done).</summary>
        public async Task<string?> Raw(Message act, IDisposable? attachment = null)
        {
            var sent = await asker.SendAsync(act with { Request = true, Deadline = Until }, attachment);
            while (true)
                if (await Told() is { } m && m.Re == sent.Seq) return (m.Attrs[HalProtocol.AttrNames.Fault] as Value.Text)?.V;
        }

        /// <summary>A consumer the tester opens, its role the name given.</summary>
        async Task<long> Make(string name) => (await Verb(Kinds.ConsumerOpen, JsonSerializer.Serialize(new { attrs = new { role = name } }))).Made!.Value;

        public async Task<Sent> Verb(string kind, string body)
        {
            var sent = await Tester.SendAsync(new Message(kind, "kernel") { Body = body });
            Assert.Equal(Verdict.Admitted, sent.Verdict);
            return sent;
        }

        public Task Policy(string origin, params Condition[] rules) => Verb(Kinds.ConditionRegister, new JsonObject
        {
            ["origin"] = origin, ["conditions"] = new JsonArray([.. rules.Select(c => JsonNode.Parse(Rules.ToJson(c)))]),
        }.ToJsonString());

        /// <summary>Every message the record holds, in its order.</summary>
        public List<Message> Record() => [.. Enumerable.Range(1, (int)Store.Load().LastSeq).Select(seq => Store.Get(seq)!.Message)];

        public async ValueTask DisposeAsync()
        {
            wrapper?.LetGo();
            foreach (var (handle, loop) in loops)
            {
                await handle.DisposeAsync();
                await loop.WaitAsync(Patience.Token);
            }
            await kernel.DisposeAsync();
            Store.Dispose();
        }
    }

    /// <summary>The record, counting the rows (messages and decisions) and the commits it wrote, and telling a test once a commit it names is in.</summary>
    sealed class Counted : CommitStore
    {
        readonly Lock gate = new();
        readonly List<(Func<Changes, bool> Which, TaskCompletionSource In)> awaited = [];
        (int Rows, int Commits) count;

        public (int Rows, int Commits) Count
        {
            get { lock (gate) return count; }
        }

        public Task Taken(string kind) => Until(c => c.Taken.Any(t => Get(t.Seq)?.Message.Kind == kind));

        /// <summary>Until a commit from now on that <paramref name="which"/> picks is in.</summary>
        public Task Until(Func<Changes, bool> which)
        {
            var commit = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (gate) awaited.Add((which, commit));
            return commit.Task.WaitAsync(Patience.Token);
        }

        public override void Commit(Changes changes)
        {
            base.Commit(changes);
            lock (gate)
            {
                count = (count.Rows + changes.Messages.Count + changes.Decisions.Count, count.Commits + 1);
                foreach (var waiting in awaited.Where(w => w.Which(changes)).ToList())
                {
                    awaited.Remove(waiting);
                    waiting.In.SetResult();
                }
            }
        }
    }
}
