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
    static MemoryStream Content(string text) => new(Encoding.UTF8.GetBytes(text));

    [Fact]
    public async Task A_caller_with_no_inbox_loop_writes_stats_moves_and_deletes_a_file_through_hal_and_no_row_holds_its_content()
    {
        await using var rig = await Rig.Open();
        var (hal, content) = (rig.Hal, $"content-{Guid.NewGuid():N}");

        Assert.True((await hal.CreateFolderAsync("/work", rig.Until)).Done);
        Assert.True((await hal.WriteWholeAsync("/work/a.txt", Content(content), rig.Until)).Done);
        var written = (await hal.StatAsync("/work/a.txt", rig.Until)).Value!;
        Assert.Equal((false, (long)Encoding.UTF8.GetByteCount(content)), (written.Folder, written.Length));
        Assert.True((await hal.MoveAsync("/work/a.txt", "/work/b.txt", rig.Until)).Done);
        Assert.Equal(content, Encoding.UTF8.GetString((await rig.Files.ReadAsync(FilePath.Parse("/work/b.txt")))!));
        Assert.True((await hal.DeleteAsync("/work/b.txt", rig.Until)).Done);
        var gone = await hal.StatAsync("/work/b.txt", rig.Until);
        Assert.True(gone.Done);
        Assert.Null(gone.Value);

        var record = rig.Record();
        Assert.Contains(record, m => m.Kind == HalProtocol.Write);
        Assert.All(record, m => Assert.DoesNotContain(content, m.Body + m.Text + m.Attrs.ToJson()));
        Assert.False(rig.CallerInbox.TryRead(out _));   // the kernel answered each call
    }

    [Fact]
    public void The_client_reads_the_platforms_faults_by_their_names() =>
        Assert.Equal(Enum.GetNames<FileFaultKind>().Union(Enum.GetNames<StartFailure>()).Union([nameof(Opened.NotHere), nameof(Opened.Damaged)]),
            Enum.GetNames<Fault>().TakeWhile(f => f != nameof(Fault.Refused)));

    [Fact]
    public async Task A_reply_the_client_cannot_read_ends_its_call_as_other()
    {
        await using var rig = await Rig.Open(serve: false);
        var calls = new[] { rig.Hal.StatAsync("/a.txt", rig.Until), rig.Hal.StatAsync("/b.txt", rig.Until) };
        foreach (var (kind, body) in new[] { (HalProtocol.Done, "not json"), ("hal.odd@1", "") })
        {
            var act = (await rig.HalSeat.Inbox.ReadAsync(Patience.Token)).Message;
            await rig.HalSeat.SendAsync(new Message(kind, rig.CallerBox, act.Message.Subject) { ReplyTo = act.Seq, Body = body });
        }
        Assert.All(await Task.WhenAll(calls).WaitAsync(Patience.Token), r => Assert.Equal(Fault.Other, r.Fault));
    }

    [Fact]
    public async Task An_act_the_gate_denies_never_reaches_the_platform()
    {
        await using var rig = await Rig.Open();
        await rig.Files.CreateFolderAsync(FilePath.Parse("/work"));
        await rig.Files.WriteWholeAsync(FilePath.Parse("/work/a.txt"), new byte[] { 1 });
        static Condition Guard(string kind, string name) =>
            new(0, Effect.Deny, new Match(kind, HalProtocol.Address, [new Test($"msg.{name}", Op.Eq, Value.Of("/work/.env"))]));
        await rig.Policy("guard", Guard(HalProtocol.Write, "path"), Guard(HalProtocol.Move, "target"));
        await rig.Policy("aside", new Condition(0, Effect.Allow, new Match("file.*", Boxes.Of(rig.HalId), [])));
        var write = new Message(HalProtocol.Write, HalProtocol.Address, "/work/.env") { Attrs = Attrs.None.With("path", "/work/.env") };

        var plain = write with { Subject = "/work/x", Attrs = Attrs.None.With("path", "/work/x") };
        Assert.Equal("Other", await rig.Raw(plain, new Throwing()));   // no stream, and its disposal throws: the service goes on
        var denied = await rig.Hal.WriteWholeAsync("/work/.env", Content("secret"), rig.Until);
        var into = await rig.Hal.MoveAsync("/work/a.txt", "/work/.env", rig.Until);
        var respelled = await rig.Hal.WriteWholeAsync("/work//.env", Content("secret"), rig.Until);   // the same place, a form the rule did not read
        Assert.Equal((Fault.Refused, Fault.Refused, Fault.BadName), (denied.Fault, into.Fault, respelled.Fault));
        Assert.Equal("BadName", await rig.Raw(plain with { Subject = "/work/ok.txt" }, Content("secret")));   // a subject a rule may read, another path acted on
        Assert.Equal("Other", await rig.Raw(write with { To = Boxes.Of(rig.HalId) }, Content("secret")));   // sent past the address the rule guards
        var flagged = new Message(HalProtocol.Delete, HalProtocol.Address, "/work/a.txt") { Attrs = Attrs.None.With("path", "/work/a.txt").With(HalProtocol.Recursive, 1) };
        Assert.Equal("BadName", await rig.Raw(flagged, Content("")));   // a flag of another kind than a rule reads: nothing is deleted
        Assert.NotNull(await rig.Files.StatAsync(FilePath.Parse("/work/a.txt")));
        Assert.Null(await rig.Files.StatAsync(FilePath.Parse("/work/.env")));
    }

    sealed class Throwing : IDisposable
    {
        public void Dispose() => throw new IOException("the disk is full");
    }

    [Fact]
    public async Task A_busy_act_is_sent_again_at_the_time_its_caller_gives()
    {
        await using var rig = await Rig.Open(new BusyOnce(new MemoryFiles()));
        var place = FilePath.Parse("/a.txt");
        var busy = await rig.Hal.WriteWholeAsync("/a.txt", Content("x"), rig.Until);
        Assert.Equal(Fault.Busy, busy.Fault);
        Assert.Contains("/a.txt", busy.Reason);

        var at = rig.Clock.Now.AddSeconds(30);
        var again = rig.Hal.WriteWholeAsync("/a.txt", Content("x"), rig.Until, notBefore: at);
        await rig.Clock.UntilWaiting(at, Patience.Token);
        Assert.Null(await rig.Files.StatAsync(place));
        rig.Clock.Now = at;
        Assert.True((await again.WaitAsync(Patience.Token)).Done);
        Assert.NotNull(await rig.Files.StatAsync(place));
    }

    [Fact]
    public async Task Acts_on_other_paths_run_side_by_side_up_to_the_number_given_and_the_next_is_read_once_one_ends()
    {
        var held = new Held(new MemoryFiles());
        await using var rig = await Rig.Open(held, many: 2);
        var writes = new[] { "/a.txt", "/b.txt", "/c.txt" }.Select(p => rig.Hal.WriteWholeAsync(p, Content(p), rig.Until)).ToList();
        var (one, two) = (await held.Next(), await held.Next());
        var unread = rig.HalSeat.Inbox.WaitToReadAsync(Patience.Token).AsTask();
        Assert.Same(unread, await Task.WhenAny(unread, held.Started.WaitToReadAsync().AsTask()));
        Assert.True(rig.HalSeat.Inbox.TryPeek(out var third));
        Assert.Equal("/c.txt", third.Message.Message.Subject);   // unread while two acts are in flight
        one.LetGo();
        var last = await held.Next();
        Assert.Equal("/c.txt", last.Path.Text);
        two.LetGo();
        last.LetGo();
        Assert.All(await Task.WhenAll(writes).WaitAsync(Patience.Token), r => Assert.True(r.Done));
    }

    [Fact]
    public async Task Acts_on_a_path_and_a_folder_above_it_run_in_the_order_read_and_a_request_s_end_stops_a_tree_delete()
    {
        var held = new Held(new MemoryFiles());
        await using var rig = await Rig.Open(held, many: 3);
        Assert.True((await rig.Hal.CreateFolderAsync("/a", rig.Until)).Done);
        var write = rig.Hal.WriteWholeAsync("/a/x.txt", Content("x"), rig.Until);
        var writing = await held.Next();
        var deadline = rig.Clock.Now.AddSeconds(30);
        var delete = rig.Hal.DeleteAsync("/a", deadline, recursive: true);
        Assert.True((await rig.Hal.StatAsync("/b", rig.Until)).Done);   // read after the delete, on another path: done beside the write
        writing.LetGo();
        Assert.True((await write.WaitAsync(Patience.Token)).Done);
        var deleting = await held.Next();
        Assert.Equal(("/a", true, false), (deleting.Path.Text, deleting.Tree, deleting.Beside));
        await rig.Clock.UntilWaiting(deadline, Patience.Token);
        rig.Clock.Now = deadline;
        Assert.Equal(Fault.TimedOut, (await delete.WaitAsync(Patience.Token)).Fault);
        Assert.True(deleting.Token.IsCancellationRequested);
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
    public async Task A_start_a_rule_denies_by_its_program_folder_variable_name_or_group_never_reaches_the_platform()
    {
        await using var rig = await Rig.Open();
        var hal = rig.Hal;
        await rig.Files.CreateFolderAsync(FilePath.Parse("/secret"));
        var group = (await hal.OpenGroupAsync(rig.Until)).Value!.Group;
        static Condition Deny(string name, Op op, string value) =>
            new(0, Effect.Deny, new Match(HalProtocol.Start, HalProtocol.Address, [new Test($"msg.{name}", op, Value.Of(value))]));
        await rig.Policy("guard", Deny(HalProtocol.Program, Op.Eq, "/tools/tool"), Deny(HalProtocol.Cwd, Op.Eq, "/secret"), Deny(HalProtocol.Env, Op.Has, "TOKEN"),
            Deny(HalProtocol.Group, Op.Eq, group));
        CallResult[] refused =
        [
            await hal.StartAsync("/tools/tool", ["exit 0"], "/work", NoVariables, rig.Until),   // a program the platform would not find: refused, not NotFound
            await hal.StartAsync(Stub, ["exit 0"], "/secret", NoVariables, rig.Until),
            await hal.StartAsync(Stub, ["exit 0"], "/work", new Dictionary<string, string> { ["TOKEN"] = "x" }, rig.Until),
            await hal.StartAsync(Stub, ["exit 0"], "/work", NoVariables, rig.Until, group: group, owner: rig.CallerId),
        ];
        Assert.All(refused, r => Assert.Equal(Fault.Refused, r.Fault));
    }

    [Fact]
    public async Task Bytes_flow_both_ways_between_a_caller_and_its_program_and_no_byte_or_variable_value_is_in_the_record()
    {
        await using var rig = await Rig.Open();
        var (hal, line, secret) = (rig.Hal, $"line-{Guid.NewGuid():N}", $"secret-{Guid.NewGuid():N}");
        using var echo = (await hal.StartAsync(Stub, ["readline; exit 0"], "/work", NoVariables, rig.Until)).Value!.Streams!;
        await Echoes(echo, line);

        var required = (await hal.EnvironmentAsync(rig.Until)).Value!;   // the caller copies what the platform needs into its start
        var given = new Dictionary<string, string>(required) { ["DAORIS_SECRET"] = secret };
        using var env = (await hal.StartAsync(Stub, ["env SystemRoot; env DAORIS_SECRET; exit 0"], "/work", given, rig.Until)).Value!.Streams!;
        var output = new StreamReader(env.Output);
        Assert.Equal(new string?[] { required["SystemRoot"], secret }, new[] { await output.ReadLineAsync(Patience.Token), await output.ReadLineAsync(Patience.Token) });

        var record = rig.Record();
        Assert.Contains(record, m => m.Kind == HalProtocol.Start && m.Attrs[HalProtocol.Env] is Value.Texts names && names.V.Contains("DAORIS_SECRET"));
        foreach (var hidden in new[] { line, secret }) Assert.All(record, m => Assert.DoesNotContain(hidden, m.Body + m.Text + m.Attrs.ToJson()));
    }

    [Fact]
    public async Task A_program_that_finishes_one_stopped_and_one_killed_are_each_told_at_tell_after_its_start_is_answered_and_caused_by_it()
    {
        await using var rig = await Rig.Open(around: processes => new Loose(processes) { EndsFirst = spec => spec.Arguments[0] == "exit 3" });
        var (hal, listener) = (rig.Hal, await rig.Caller("listener"));
        async Task<ProgramStarted> Start(string script, string? tell = null) => (await hal.StartAsync(Stub, [script], "/work", NoVariables, rig.Until, tell: tell)).Value!;
        var finishes = await Start("exit 3", Boxes.Of(listener.Id));   // it ended before its start was answered
        var stopped = await Start("onbreak 7; print ready; hang");
        var killed = await Start("hang");
        Assert.Equal("ready", await Line(stopped.Streams!.Output));   // it took the signal before the ask
        Assert.True((await hal.StopAsync(stopped.Tree, rig.CallerId, rig.Until)).Done);
        Assert.True((await hal.KillAsync(killed.Tree, rig.CallerId, rig.Until)).Done);

        var told = new Dictionary<string, Message> { [finishes.Tree] = await rig.Told(listener.Seat) };
        for (var each = 0; each < 2; each++)
            if (await rig.Told() is var m && Text(m, HalProtocol.Tree) is { } tree) told[tree] = m;
        Assert.Equal(("Finished", 3d), (Text(told[finishes.Tree], HalProtocol.End), Number(told[finishes.Tree], HalProtocol.Code)));
        Assert.Equal(("Stopped", 7d), (Text(told[stopped.Tree], HalProtocol.End), Number(told[stopped.Tree], HalProtocol.Code)));
        Assert.Equal("Killed", Text(told[killed.Tree], HalProtocol.End));
        Assert.All(told, t => Assert.Equal((HalProtocol.ProcEnded, long.Parse(t.Key), rig.CallerId, Stub),
            (t.Value.Kind, t.Value.Cause, (long)Number(t.Value, HalProtocol.For)!, Text(t.Value, HalProtocol.Program))));   // a tree in no group is named by its start
        var record = rig.Record();
        int At(string kind, Func<Message, long?> about, string tree) => record.FindIndex(m => m.Kind == kind && about(m) == long.Parse(tree));
        Assert.All(told.Keys, tree => Assert.InRange(At(HalProtocol.Done, m => m.ReplyTo, tree), 0, At(HalProtocol.ProcEnded, m => m.Cause, tree) - 1));
    }

    [Fact]
    public async Task At_a_process_cap_of_one_a_second_start_answers_at_cap_the_cap_is_told_and_the_first_runs_on()
    {
        await using var rig = await Rig.Open();
        var hal = rig.Hal;
        var opened = (await hal.OpenGroupAsync(rig.Until, caps: new GroupCaps(Processes: 1))).Value!;
        Assert.Equal(new GroupCaps(Processes: 1), opened.Caps);
        using var first = (await hal.StartAsync(Stub, ["echo"], "/work", NoVariables, rig.Until, group: opened.Group, owner: rig.CallerId)).Value!.Streams!;
        var second = await hal.StartAsync(Stub, ["exit 0"], "/work", NoVariables, rig.Until, group: opened.Group, owner: rig.CallerId);
        Assert.Equal(Fault.AtCap, second.Fault);
        var reached = await rig.Told();
        Assert.Equal((HalProtocol.GroupReached, opened.Group, "Processes", long.Parse(opened.Group)),
            (reached.Kind, Text(reached, HalProtocol.Group), Text(reached, HalProtocol.Cap), reached.Cause));
        await Echoes(first, "still");
    }

    [Fact]
    public async Task Killing_an_outer_group_ends_its_inner_groups_program_and_once_it_ended_a_start_in_the_inner_answers_group_ended()
    {
        await using var rig = await Rig.Open();
        var (hal, me) = (rig.Hal, rig.CallerId);
        var outer = (await hal.OpenGroupAsync(rig.Until)).Value!.Group;
        var inner = (await hal.OpenGroupAsync(rig.Until, within: outer, owner: me)).Value!.Group;
        var program = (await hal.StartAsync(Stub, ["hang"], "/work", NoVariables, rig.Until, group: inner, owner: me)).Value!;
        Assert.StartsWith($"{inner}/", program.Tree);
        Assert.True((await hal.KillGroupAsync(outer, me, rig.Until)).Done);
        var ended = await rig.Told();
        Assert.Equal((program.Tree, "Killed"), (Text(ended, HalProtocol.Tree), Text(ended, HalProtocol.End)));
        Assert.True((await hal.EndGroupAsync(outer, me, rig.Until)).Done);
        Assert.Equal(Fault.GroupEnded, (await hal.StartAsync(Stub, ["exit 0"], "/work", NoVariables, rig.Until, group: inner, owner: me)).Fault);
    }

    [Fact]
    public async Task A_principal_that_ends_ends_its_trees_and_groups_with_all_in_them_and_anothers_elsewhere_run_on()
    {
        await using var rig = await Rig.Open();
        var (a, b) = (await rig.Caller("a"), await rig.Caller("b"));
        var alone = (await a.Hal.StartAsync(Stub, ["hang"], "/work", NoVariables, rig.Until, tell: rig.CallerBox)).Value!;
        var group = (await a.Hal.OpenGroupAsync(rig.Until)).Value!.Group;
        var inGroup = (await a.Hal.StartAsync(Stub, ["hang"], "/work", NoVariables, rig.Until, group: group, owner: a.Id, tell: rig.CallerBox)).Value!;
        var theirs = (await b.Hal.StartAsync(Stub, ["hang"], "/work", NoVariables, rig.Until, group: group, owner: a.Id, tell: rig.CallerBox)).Value!;
        using var other = (await b.Hal.StartAsync(Stub, ["echo"], "/work", NoVariables, rig.Until)).Value!.Streams!;
        await rig.End(a.Id);
        Message[] ended = [await rig.Told(), await rig.Told(), await rig.Told()];
        Assert.Equal(new Dictionary<string, double?> { [alone.Tree] = a.Id, [inGroup.Tree] = a.Id, [theirs.Tree] = b.Id },
            ended.ToDictionary(m => Text(m, HalProtocol.Tree)!, m => Number(m, HalProtocol.For)));   // another's program in its group too
        Assert.All(ended, m => Assert.Equal("Killed", Text(m, HalProtocol.End)));
        Assert.Equal(Fault.NotFound, (await rig.Hal.KillGroupAsync(group, a.Id, rig.Until)).Fault);   // its group left with it
        await Echoes(other, "still");
    }

    [Fact]
    public async Task A_start_whose_platform_call_outlasts_its_deadline_leaves_nothing_running()
    {
        Loose loose = null!;
        await using var rig = await Rig.Open(around: processes => loose = new Loose(processes, hold: true));
        var deadline = rig.Clock.Now.AddSeconds(30);
        var start = rig.Hal.StartAsync(Stub, ["hang"], "/work", NoVariables, deadline);
        await loose.Began.WaitAsync(Patience.Token);
        await rig.Clock.UntilWaiting(deadline, Patience.Token);
        rig.Clock.Now = deadline;
        Assert.Equal(Fault.TimedOut, (await start.WaitAsync(Patience.Token)).Fault);
        loose.LetGo();
        Assert.Equal(ExitKind.Killed, (await (await loose.Next()).Exited.WaitAsync(Patience.Token)).Kind);
        Assert.True((await rig.Hal.StatAsync("/work", rig.Until)).Done);   // read once the start's turn has finished
        var record = rig.Record();
        var tree = record.FindIndex(m => m.Kind == HalProtocol.Start) + 1;   // a tree in no group is named by its start
        Assert.DoesNotContain(record, m => m.Kind == HalProtocol.ProcEnded && m.Cause == tree);
        Assert.Equal(Fault.NotFound, (await rig.Hal.KillAsync($"{tree}", rig.CallerId, rig.Until)).Fault);
    }

    [Fact]
    public async Task An_act_taken_before_hals_seat_leaves_is_still_answered()
    {
        var held = new Held(new MemoryFiles());
        Loose loose = null!;
        await using var rig = await Rig.Open(held, many: 2, around: processes => loose = new Loose(processes, hold: true));
        var write = rig.Hal.WriteWholeAsync("/a.txt", Content("x"), rig.Until);
        var start = rig.Hal.StartAsync(Stub, ["hang"], "/work", NoVariables, rig.Until);
        var writing = await held.Next();
        await loose.Began.WaitAsync(Patience.Token);
        await rig.HalSeat.DisposeAsync();
        var fired = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using (writing.Token.Register(() => fired.TrySetResult())) await fired.Task.WaitAsync(Patience.Token);   // the seat left: each take's token fired, each request still open
        writing.LetGo();
        loose.LetGo();
        using var streams = (await start.WaitAsync(Patience.Token)).Value!.Streams!;
        var cut = await write.WaitAsync(Patience.Token);
        Assert.Equal(Fault.Busy, cut.Fault);
        Assert.Contains("sending it again finishes it", cut.Reason);
    }

    [Fact]
    public async Task A_program_whose_streams_its_caller_lets_go_ends()
    {
        await using var rig = await Rig.Open();
        var started = (await rig.Hal.StartAsync(Stub, ["hang"], "/work", NoVariables, rig.Until)).Value!;
        started.Streams!.Dispose();
        var ended = await rig.Told();
        Assert.Equal((HalProtocol.ProcEnded, started.Tree, "Killed"), (ended.Kind, Text(ended, HalProtocol.Tree), Text(ended, HalProtocol.End)));
    }

    [Fact]
    public async Task Once_the_inbox_ends_nothing_hal_started_runs()
    {
        Loose loose = null!;
        await using var rig = await Rig.Open(around: processes => loose = new Loose(processes));
        var hal = rig.Hal;
        var group = (await hal.OpenGroupAsync(rig.Until)).Value!.Group;
        using var inGroup = (await hal.StartAsync(Stub, ["hang"], "/work", NoVariables, rig.Until, group: group, owner: rig.CallerId)).Value!.Streams!;
        using var alone = (await hal.StartAsync(Stub, ["hang"], "/work", NoVariables, rig.Until)).Value!.Streams!;
        ITree[] trees = [await loose.Next(), await loose.Next()];
        await rig.StopHal();
        Assert.All(await Task.WhenAll(trees.Select(t => t.Exited)).WaitAsync(Patience.Token), exit => Assert.Equal(ExitKind.Killed, exit.Kind));
    }

    [Fact]
    public async Task An_act_that_differs_from_what_the_gate_read_or_names_what_it_cannot_judge_is_refused()
    {
        await using var rig = await Rig.Open();
        var (hal, me, someone) = (rig.Hal, rig.CallerId, rig.HalId);
        var group = (await hal.OpenGroupAsync(rig.Until)).Value!.Group;
        var program = (await hal.StartAsync(Stub, ["hang"], "/work", NoVariables, rig.Until, group: group, owner: me)).Value!;
        using var streams = program.Streams!;
        CallResult[] refused =
        [
            await hal.StartAsync(Stub, ["exit 0"], "/work", NoVariables, rig.Until, group: group, owner: someone),
            await hal.KillGroupAsync(group, someone, rig.Until),
            await hal.KillAsync(program.Tree, someone, rig.Until),
            await hal.StartAsync("stub", ["exit 0"], "/work", NoVariables, rig.Until),   // found where, the gate cannot say
        ];
        Assert.All(refused, r => Assert.Equal(Fault.BadName, r.Fault));
        var unnamed = new Message(HalProtocol.Start, HalProtocol.Address, Stub)
        {
            Attrs = Attrs.None.With(HalProtocol.Program, Stub).With(HalProtocol.Cwd, "/work").With(HalProtocol.Env, Value.List("A")),
        };
        Assert.Equal("BadName", await rig.Raw(unnamed, new ProgramEnvironment(new Dictionary<string, string> { ["A"] = "1", ["B"] = "2" })));
    }

    static Confidential Secret(string text) => new(Encoding.UTF8.GetBytes(text));

    static Confidential Copy(Confidential value) => new(value.Bytes.ToArray());

    static bool Zero(Confidential value) => !value.Bytes.ContainsAnyExcept((byte)0);

    [Fact]
    public async Task A_value_sealed_opens_to_itself_under_its_label_each_confidential_is_zero_once_used_and_the_record_holds_the_label_alone()
    {
        await using var rig = await Rig.Open();
        var (hal, label, secret) = (rig.Hal, "vault/github", $"secret-{Guid.NewGuid():N}");
        var plain = Secret(secret);
        var envelope = (await hal.SealAsync(label, plain, rig.Until)).Value!;
        var sealedForm = Convert.ToBase64String(envelope.Bytes);
        var opened = (await hal.OpenAsync(label, envelope, rig.Until)).Value!;
        Assert.Equal(secret, Encoding.UTF8.GetString(opened.Bytes));
        Assert.True((await hal.StatAsync("/work", rig.Until)).Done);   // read once the open's turn has finished
        opened.Dispose();
        Assert.All(new[] { plain, envelope, opened }, c => Assert.True(Zero(c)));

        var record = rig.Record();
        Assert.Equal([label, label], record.Where(m => m.Kind is HalProtocol.Seal or HalProtocol.Open).Select(m => Text(m, HalProtocol.Label)));
        foreach (var hidden in new[] { secret, sealedForm }) Assert.All(record, m => Assert.DoesNotContain(hidden, m.Body + m.Text + m.Attrs.ToJson()));
    }

    [Fact]
    public async Task An_open_or_a_start_a_rule_denies_by_its_label_and_program_opens_nothing_and_starts_nothing()
    {
        Loose loose = null!;
        await using var rig = await Rig.Open(around: processes => loose = new Loose(processes));
        var (hal, label) = (rig.Hal, "vault/deploy");
        var envelope = (await hal.SealAsync(label, Secret("x"), rig.Until)).Value!;
        await rig.Policy("guard",
            new Condition(0, Effect.Deny, new Match(HalProtocol.Open, HalProtocol.Address, [new Test($"msg.{HalProtocol.Label}", Op.Glob, Value.Of("vault/*"))])),
            new Condition(0, Effect.Deny, new Match(HalProtocol.Start, HalProtocol.Address,
                [new Test($"msg.{HalProtocol.Sealed}", Op.Has, Value.Of(label)), new Test($"msg.{HalProtocol.Program}", Op.Ne, Value.Of("/tools/deploy"))])));
        var open = await hal.OpenAsync(label, Copy(envelope), rig.Until);
        var start = await hal.StartAsync(Stub, ["env TOKEN; exit 0"], "/work", NoVariables, rig.Until, sealedVariables: new Dictionary<string, (string, Confidential)>
        {
            ["TOKEN"] = (label, envelope),
        });
        Assert.Equal((Fault.Refused, Fault.Refused), (open.Fault, start.Fault));
        Assert.Equal(0, rig.Seal.Opens);
        Assert.False(loose.Began.IsCompleted);
    }

    [Fact]
    public async Task A_value_that_does_not_open_as_its_act_names_it_answers_its_fault_and_a_start_carrying_it_starts_nothing()
    {
        Loose loose = null!;
        await using var rig = await Rig.Open(around: processes => loose = new Loose(processes));
        var hal = rig.Hal;
        var a = (await hal.SealAsync("vault/a", Secret("a"), rig.Until)).Value!;
        Task<CallResult<ProgramStarted>> Start(string label, Confidential envelope) => hal.StartAsync(Stub, ["exit 0"], "/work", NoVariables, rig.Until,
            sealedVariables: new Dictionary<string, (string, Confidential)> { ["TOKEN"] = (label, envelope) });
        CallResult[] damaged = [await hal.OpenAsync("vault/b", Copy(a), rig.Until), await hal.OpenAsync("vault/a", new(new MemorySeal().Seal([1])), rig.Until)];
        Assert.All(damaged, r => Assert.Equal(Fault.Damaged, r.Fault));
        Assert.Equal(Fault.BadName, (await Start("vault/b", Copy(a))).Fault);   // sealed as another label than the one the gate read
        var elsewhere = new Message(HalProtocol.Start, HalProtocol.Address, Stub)
        {
            Attrs = Attrs.None.With(HalProtocol.Program, Stub).With(HalProtocol.Cwd, "/work").With(HalProtocol.Env, Value.List("OTHER", "TOKEN"))
                .With(HalProtocol.Sealed, Value.List("vault/a")).With(HalProtocol.SealedAs("vault/a"), "OTHER"),
        };
        var given = new ProgramEnvironment(new Dictionary<string, string> { ["OTHER"] = "o" }, new Dictionary<string, Confidential> { ["TOKEN"] = Copy(a) });
        Assert.Equal("BadName", await rig.Raw(elsewhere, given));   // its variable another than the one the value goes into
        var hidden = $"hidden-{Guid.NewGuid():N}";
        var bytes = (await hal.SealAsync("vault/bytes", new([.. Encoding.UTF8.GetBytes(hidden), 0xFF]), rig.Until)).Value!;
        var notText = await Start("vault/bytes", bytes);
        Assert.Equal(Fault.BadName, notText.Fault);
        Assert.Contains("vault/bytes", notText.Reason);
        Assert.All(new[] { hidden, "FF" }, part => Assert.DoesNotContain(part, notText.Reason));

        rig.Seal.Here = false;
        Assert.Equal(Fault.NotHere, (await hal.OpenAsync("vault/a", Copy(a), rig.Until)).Fault);
        var away = await Start("vault/a", a);
        Assert.Equal(Fault.NotHere, away.Fault);
        Assert.Contains("vault/a", away.Reason);
        Assert.False(loose.Began.IsCompleted);
    }

    [Fact]
    public async Task A_start_whose_sealed_values_or_program_differ_from_its_act_is_refused_before_any_opening_it_need_not_make_and_nothing_starts()
    {
        Loose loose = null!;
        await using var rig = await Rig.Open(around: processes => loose = new Loose(processes), paths: new Refusing(new MemoryPaths(), "/tools/refused"));
        var a = (await rig.Hal.SealAsync("vault/a", Secret("a"), rig.Until)).Value!;
        static Message Act(string program, string[] env, string[] labels, params (string Label, string Variable)[] pairs) => new(HalProtocol.Start, HalProtocol.Address, program)
        {
            Attrs = pairs.Aggregate(Attrs.None.With(HalProtocol.Program, program).With(HalProtocol.Cwd, "/work").With(HalProtocol.Env, Value.List(env))
                .With(HalProtocol.Sealed, Value.List(labels)), (attrs, p) => attrs.With(HalProtocol.SealedAs(p.Label), p.Variable)),
        };
        static ProgramEnvironment Given(Confidential? token, IReadOnlyDictionary<string, string>? values = null) =>
            new(values ?? NoVariables, token is null ? null : new Dictionary<string, Confidential> { ["TOKEN"] = token });
        (Message Act, ProgramEnvironment Given, string Fault, int Opens)[] refused =
        [
            (Act(Stub, ["TOKEN"], ["vault/a"], ("vault/a", "TOKEN")), Given(Copy(a), new Dictionary<string, string> { ["TOKEN"] = "p" }), "BadName", 0),   // both plain and sealed
            (Act(Stub, ["TOKEN"], ["vault/a"], ("vault/a", "TOKEN"), ("x", "TOKEN")), Given(Copy(a)), "BadName", 0),   // a sealed.x with no label x
            (Act(Stub, ["OTHER"], ["vault/a"], ("vault/a", "OTHER")), Given(null, new Dictionary<string, string> { ["OTHER"] = "o" }), "BadName", 0),   // no envelope
            (Act(Stub, ["TOKEN"], [""], ("", "TOKEN")), Given(Copy(a)), "BadName", 0),
            (Act(Stub, ["TOKEN"], ["\uD800"], ("\uD800", "TOKEN")), Given(Copy(a)), "BadName", 0),   // a lone surrogate, no text
            (Act("/tools/refused", ["TOKEN"], ["vault/a"], ("vault/a", "TOKEN")), Given(Copy(a)), "BadName", 0),   // a program the system cannot carry
            (Act(Stub, ["TOKEN"], ["vault/a"], ("vault/a", "TOKEN")), Given(new(rig.Seal.Seal("x"u8))), "Damaged", 1),   // sealed, but not framed by Hal
        ];
        var answered = new List<(string?, int)>();
        foreach (var (act, given, _, _) in refused)
        {
            var before = rig.Seal.Opens;
            answered.Add((await rig.Raw(act, given), rig.Seal.Opens - before));
        }
        Assert.Equal(refused.Select(r => ((string?)r.Fault, r.Opens)), answered);
        Assert.False(loose.Began.IsCompleted);
    }

    [Fact]
    public async Task A_program_given_a_sealed_variable_reads_its_value_the_record_pairs_its_label_with_the_variable_and_the_envelope_is_zero_after()
    {
        await using var rig = await Rig.Open();
        var (hal, label, secret) = (rig.Hal, "vault/token", $"secret-{Guid.NewGuid():N}");
        var envelope = (await hal.SealAsync(label, Secret(secret), rig.Until)).Value!;
        using var program = (await hal.StartAsync(Stub, ["env TOKEN; env PLAIN; exit 0"], "/work", new Dictionary<string, string> { ["PLAIN"] = "p" }, rig.Until,
            sealedVariables: new Dictionary<string, (string, Confidential)> { ["TOKEN"] = (label, envelope) })).Value!.Streams!;
        var output = new StreamReader(program.Output);
        Assert.Equal(new string?[] { secret, "p" }, new[] { await output.ReadLineAsync(Patience.Token), await output.ReadLineAsync(Patience.Token) });
        Assert.True((await hal.StatAsync("/work", rig.Until)).Done);   // read once the start's turn has finished
        Assert.True(Zero(envelope));

        var record = rig.Record();
        var start = Assert.Single(record, m => m.Kind == HalProtocol.Start);
        Assert.Equal((Value.List("PLAIN", "TOKEN"), Value.List(label), "TOKEN"),
            (start.Attrs[HalProtocol.Env], start.Attrs[HalProtocol.Sealed], Text(start, HalProtocol.SealedAs(label))));
        Assert.All(record, m => Assert.DoesNotContain(secret, m.Body + m.Text + m.Attrs.ToJson()));
    }

    /// <summary>The files as they are, for a test's wrapper to change the acts it means.</summary>
    class Through(IFiles inner) : IFiles
    {
        public virtual ValueTask WriteWholeAsync(FilePath path, ReadOnlyMemory<byte> content, CancellationToken ct = default) => inner.WriteWholeAsync(path, content, ct);
        public virtual ValueTask DeleteAsync(FilePath path, bool tree = false, CancellationToken ct = default) => inner.DeleteAsync(path, tree, ct);
        public ValueTask<byte[]?> ReadAsync(FilePath path, CancellationToken ct = default) => inner.ReadAsync(path, ct);
        public Stream OpenRead(FilePath path) => inner.OpenRead(path);
        public ValueTask<Entry?> StatAsync(FilePath path) => inner.StatAsync(path);
        public IAsyncEnumerable<Entry> ListAsync(FilePath folder) => inner.ListAsync(folder);
        public ValueTask CreateFolderAsync(FilePath folder) => inner.CreateFolderAsync(folder);
        public ValueTask MoveAsync(FilePath from, FilePath to) => inner.MoveAsync(from, to);
        public IWatch Watch(FilePath folder, int most) => inner.Watch(folder, most);
    }

    /// <summary>The files, refusing the first whole write as held by another program.</summary>
    sealed class BusyOnce(IFiles inner) : Through(inner)
    {
        int busy = 1;

        public override ValueTask WriteWholeAsync(FilePath path, ReadOnlyMemory<byte> content, CancellationToken ct = default) =>
            Interlocked.Exchange(ref busy, 0) == 1 ? throw new FileFault(FileFaultKind.Busy, path, $"'{path}' is held by another program") : base.WriteWholeAsync(path, content, ct);
    }

    /// <summary>The files, holding each whole write and delete as it starts until the test lets it go or its token fires.</summary>
    sealed class Held(IFiles inner) : Through(inner)
    {
        readonly Channel<Hold> started = Channel.CreateUnbounded<Hold>();

        public ChannelReader<Hold> Started => started.Reader;

        public Task<Hold> Next() => started.Reader.ReadAsync(Patience.Token).AsTask();

        public override async ValueTask WriteWholeAsync(FilePath path, ReadOnlyMemory<byte> content, CancellationToken ct = default)
        {
            await Holding(path, false, ct);
            await base.WriteWholeAsync(path, content, ct);
        }

        public override async ValueTask DeleteAsync(FilePath path, bool tree = false, CancellationToken ct = default)
        {
            await Holding(path, tree, ct);
            await base.DeleteAsync(path, tree, ct);
        }

        int open;

        async Task Holding(FilePath path, bool tree, CancellationToken ct)
        {
            var hold = new Hold(path, tree, ct, Interlocked.Increment(ref open) > 1);
            try
            {
                started.Writer.TryWrite(hold);
                await hold.Gone.WaitAsync(ct);
            }
            finally { Interlocked.Decrement(ref open); }
        }
    }

    /// <summary>An act held as it starts, and whether another was held then.</summary>
    sealed record Hold(FilePath Path, bool Tree, CancellationToken Token, bool Beside)
    {
        readonly TaskCompletionSource go = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Gone => go.Task;

        public void LetGo() => go.SetResult();
    }

    /// <summary>The processes, handing the test each tree started, in a group or in none; with `hold`, a start in no group waits as it begins until the
    /// test lets it go, and one <see cref="EndsFirst"/> picks returns once its program has ended.</summary>
    sealed class Loose(IProcesses inner, bool hold = false) : IProcesses
    {
        readonly Channel<ITree> trees = Channel.CreateUnbounded<ITree>();
        readonly TaskCompletionSource began = new(TaskCreationOptions.RunContinuationsAsynchronously), go = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Func<StartSpec, bool> EndsFirst { get; init; } = _ => false;

        public Task Began => began.Task;

        public void LetGo() => go.SetResult();

        public Task<ITree> Next() => trees.Reader.ReadAsync(Patience.Token).AsTask();

        public StartResult Start(StartSpec spec)
        {
            began.TrySetResult();
            if (hold) go.Task.Wait(Patience.Token);
            var started = inner.Start(spec);
            if (started is StartResult.Started { Tree: var tree })
            {
                trees.Writer.TryWrite(tree);
                if (EndsFirst(spec)) tree.Exited.Wait(Patience.Token);
            }
            return started;
        }

        public IReadOnlyDictionary<string, string> RequiredEnvironment => inner.RequiredEnvironment;

        public IGroup OpenGroup() => new Handing(inner.OpenGroup(), trees.Writer);

        /// <summary>A group as it is, handing the test each tree started in it and in its groups.</summary>
        sealed class Handing(IGroup group, ChannelWriter<ITree> trees) : IGroup
        {
            public StartResult Start(StartSpec spec)
            {
                var started = group.Start(spec);
                if (started is StartResult.Started { Tree: var tree }) trees.TryWrite(tree);
                return started;
            }

            public IReadOnlyDictionary<string, string> RequiredEnvironment => group.RequiredEnvironment;
            public IGroup OpenGroup() => new Handing(group.OpenGroup(), trees);
            public void RequestStop() => group.RequestStop();
            public void Kill() => group.Kill();
            public Usage Measure() => group.Measure();
            public Caps Cap(Caps caps) => group.Cap(caps);
            public ValueTask DisposeAsync() => group.DisposeAsync();

            public event Action<CapReached>? Reached
            {
                add => group.Reached += value;
                remove => group.Reached -= value;
            }
        }
    }

    /// <summary>The paths, refusing one path as a system that cannot carry it does.</summary>
    sealed class Refusing(IPaths inner, string refused) : IPaths
    {
        public FilePath FromSystem(string text) => inner.FromSystem(text);

        public string ToSystem(FilePath path) => path.Text == refused ? throw new ArgumentException($"'{path}' cannot be carried") : inner.ToSystem(path);
    }

    /// <summary>The seal stand-in, counting what it opens.</summary>
    sealed class CountedSeal : ISeal
    {
        readonly MemorySeal inner = new();
        int opens;

        public int Opens => opens;

        public bool Here { set => inner.Here = value; }

        public byte[] Seal(ReadOnlySpan<byte> plain) => inner.Seal(plain);

        public Opened Open(ReadOnlySpan<byte> sealedValue)
        {
            Interlocked.Increment(ref opens);
            return inner.Open(sealedValue);
        }
    }

    /// <summary>The kernel on an in-memory record with the fake clock, its one member `owner` holding every act; the principal `hal` reading the address
    /// `hal` and observing principals' ends, the Hal service over the files, the processes stand-in (the stub registered as <see cref="Stub"/>, run in `/work`)
    /// and the seal stand-in, carrying out `many` acts at once unless the test reads its seat itself, and allowed to tell its events anywhere; and a caller
    /// allowed the file, group, program and seal acts to `hal`, which reads no inbox: the kernel answers its calls, and what it reads there is what Hal told it.</summary>
    sealed class Rig : IAsyncDisposable
    {
        static readonly Charter Charter = new([new("owner")],
            [new Condition(0, Effect.Allow, new Match("*", "*", [new Test("principal.name", Op.Eq, Value.Of("owner"))]))]);

        readonly SqliteStore store = new(":memory:");
        readonly Microkernel kernel;
        readonly Seat owner;
        readonly List<(Seat Seat, Task Loop)> loops = [];
        Seat asker = null!;

        Rig(IFiles files)
        {
            Files = files;
            kernel = Microkernel.Open(store, Clock, Charter);
            owner = kernel.Attach(kernel.Member("owner"));
        }

        public FakeClock Clock { get; } = new();
        public IFiles Files { get; }
        public CountedSeal Seal { get; } = new();
        public HalClient Hal { get; private set; } = null!;
        public long HalId { get; private set; }
        public Seat HalSeat { get; private set; } = null!;
        public string CallerBox => Boxes.Of(asker.Principal);
        public long CallerId => asker.Principal;
        public ChannelReader<Delivery> CallerInbox => asker.Inbox;
        public DateTimeOffset Until => Clock.Now.AddHours(1);

        /// <summary><paramref name="around"/>, where given, wraps the processes stand-in the service is handed.</summary>
        public static async Task<Rig> Open(IFiles? files = null, bool serve = true, int many = 1, Func<IProcesses, IProcesses>? around = null, IPaths? paths = null)
        {
            var rig = new Rig(files ?? new MemoryFiles());
            await rig.Files.CreateFolderAsync(FilePath.Parse("/work"));
            var processes = new FakeProcesses(rig.Files) { RequiredEnvironment = new Dictionary<string, string> { ["SystemRoot"] = "C:/Windows" } };
            processes.Register(Stub, Behaviour.Run);
            rig.HalId = await rig.Make("hal");
            await rig.Verb(Kinds.AddressBind, JsonSerializer.Serialize(new { name = HalProtocol.Address, holder = Boxes.Of(rig.HalId) }));
            var ends = HalProtocol.EndsWatch;
            await rig.Verb(Kinds.AddressBind, JsonSerializer.Serialize(new
            {
                name = HalProtocol.Ends, holder = Boxes.Of(rig.HalId), observes = new { kind = ends.Kind, to = ends.To, subject = ends.Subject },
            }));
            var caller = await rig.Make("caller");
            await rig.Policy("caller", [.. new[] { "file.*", "group.*", "proc.*", "seal.*" }.Select(kind => new Condition(0, Effect.Allow, new Match(kind, HalProtocol.Address, [])))]);
            await rig.Policy("hal", [.. new[] { HalProtocol.ProcEnded, HalProtocol.GroupReached }.Select(kind => new Condition(0, Effect.Allow, new Match(kind, "*", [])))]);
            rig.HalSeat = rig.kernel.Attach(rig.HalId);
            rig.loops.Add((rig.HalSeat, serve ? new HalService(rig.HalSeat, rig.Files, around?.Invoke(processes) ?? processes, paths ?? new MemoryPaths(), rig.Seal, many).RunAsync() : Task.CompletedTask));
            rig.asker = rig.kernel.Attach(caller);
            rig.Hal = new HalClient(rig.asker);
            rig.loops.Add((rig.asker, Task.CompletedTask));
            return rig;
        }

        /// <summary>Another caller, allowed what the first is, reading no inbox but what it is told.</summary>
        public async Task<(long Id, HalClient Hal, Seat Seat)> Caller(string name)
        {
            var seat = kernel.Attach(await Make(name));
            loops.Add((seat, Task.CompletedTask));
            return (seat.Principal, new HalClient(seat), seat);
        }

        /// <summary>The owner ends a principal, as the kernel's verb does.</summary>
        public Task End(long principal) => Verb(Kinds.PrincipalEnd, JsonSerializer.Serialize(new { principal }));

        /// <summary>Hal's seat leaves, as it does when Daoris stops, and its service finishes.</summary>
        public async Task StopHal()
        {
            await HalSeat.DisposeAsync();
            await loops[0].Loop.WaitAsync(Patience.Token);
        }

        /// <summary>The next message Hal told the caller, or the seat given, settled.</summary>
        public async Task<Message> Told(Seat? at = null)
        {
            var seat = at ?? asker;
            var d = await seat.Inbox.ReadAsync(Patience.Token);
            await seat.Done(d);
            return d.Message.Message;
        }

        /// <summary>Sends an act as the caller, past its client, and returns the fault the service answered (none where it was done).</summary>
        public async Task<string?> Raw(Message act, IDisposable attachment)
        {
            var sent = await asker.SendAsync(act with { Request = true, Deadline = Until }, attachment);
            while (true)
            {
                var d = await Other();
                await asker.Done(d);
                if (d.Message.Message.ReplyTo == sent.Seq) return (d.Message.Message.Attrs[HalProtocol.FaultKind] as Value.Text)?.V;
            }
        }

        /// <summary>The next delivery in the caller's inbox: what no call of its client awaits.</summary>
        public Task<Delivery> Other() => asker.Inbox.ReadAsync(Patience.Token).AsTask();

        async Task<long> Make(string name) => (await Verb(Kinds.PrincipalCreate, JsonSerializer.Serialize(new { name }))).Made!.Value;

        async Task<Sent> Verb(string kind, string body)
        {
            var sent = await owner.SendAsync(new Message(kind, Kinds.Kernel, "kernel") { Body = body });
            Assert.Equal(Verdict.Delivered, sent.Verdict);
            return sent;
        }

        public Task Policy(string origin, params Condition[] rules) => Verb(Kinds.ConditionRegister, new JsonObject
        {
            ["origin"] = origin, ["conditions"] = new JsonArray([.. rules.Select(c => JsonNode.Parse(Rules.ToJson(c)))]),
        }.ToJsonString());

        /// <summary>Every message the record holds, in its order.</summary>
        public List<Message> Record() => [.. Enumerable.Range(1, (int)store.Load().LastSeq).Select(seq => store.Get(seq)!.Message)];

        public async ValueTask DisposeAsync()
        {
            foreach (var (seat, loop) in loops)
            {
                await seat.DisposeAsync();
                await loop.WaitAsync(Patience.Token);
            }
            await kernel.DisposeAsync();
            store.Dispose();
        }
    }
}
