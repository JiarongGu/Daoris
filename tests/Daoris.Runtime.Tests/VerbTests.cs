using System.Collections.Immutable;
using Daoris.Hal.Protocol;
using Daoris.Kernel;
using Daoris.Testing;
using Daoris.Runtime.Protocol;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Runtime.Tests;

public sealed class VerbTests
{
    // The chat, whoever was asked into it with the first words, and a request to both under the key a window would give it.
    static async Task<(string Chat, string Guest, Message Both)> Pair(Rig rig)
    {
        var start = rig.Starting("hello");
        var chat = (await rig.Window.CallAsync(start with { Attrs = start.Attrs.With(OthersAttr, """[{"role":"builder"}]""") })
            .WaitAsync(Patience.Token)).Reply!.Message.Subject;
        await rig.Until(Rig.Became(chat, SessionState.WaitingOnPerson));
        var guest = (await rig.Until(m => m.Message.Kind == Requested && m.Message.Subject != chat))[^1].Message.Subject;
        await rig.Until(Rig.Became(guest, SessionState.WaitingOnPerson));
        return (chat, guest, new Message(Say, chat) { Key = "both", Request = true, Deadline = rig.Clock.Now.AddHours(1), Body = "both",
            Attrs = Attrs.None.With(ToAttr, Value.List([chat, guest])) });
    }

    static int Heard(Rig rig, string id, string text) => rig.Record().Count(m => m.Message.Subject == id
        && (m.Message.Kind == Requested && Rig.Body(m)["brief"]?.ToString() == text || m.Message.Kind == Entered && Rig.Body(m)["entry"]!["kind"]!.ToString() == Entry.Message && Rig.Body(m)["entry"]!["text"]!.ToString() == text));

    /// <summary>The session does something else until the test ends it, and the words for it wait.</summary>
    static TaskCompletionSource Occupied(Rig rig, string id)
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Assert.True(rig.Service.LifeOf(id)!.Post(new Life.Lookup<bool>(async (_, _) => { await release.Task.WaitAsync(Patience.Token); return true; })));
        return release;
    }

    [Fact]
    public async Task A_failed_first_invitation_leaves_the_chat_and_only_that_invitation_to_retry()
    {
        var settings = System.Text.Json.Nodes.JsonNode.Parse(Rig.Machine())!;
        settings["companions"] = System.Text.Json.Nodes.JsonNode.Parse("""{"wren":{"name":"Wren","instructions":"Welcome visitors."}}""");
        await using var rig = await Rig.Open(settings.ToJsonString(), null, new Scripted(Rig.Provider, handsBack: false));
        const string guests = """[{"companion":"wren","role":"builder"}]""";
        var opening = new Message(Start, "window") { Key = "weekend", Request = true, Deadline = rig.Clock.Now.AddHours(1),
            Body = "when?", Attrs = Attrs.None.With("role", "builder").With(OthersAttr, guests) };
        rig.Finding = (_, _) => throw new ArgumentException("folder unavailable");
        var first = (await rig.Window.CallAsync(opening).WaitAsync(Patience.Token)).Reply!;
        var answer = first.Message;
        Assert.Equal(Started, answer.Kind);
        Assert.Contains("Wren", answer.Text);
        Assert.Contains("folder unavailable", answer.Text);
        Assert.Equal(guests, Assert.IsType<Value.Text>(answer.Attrs[BringAttr]).V);
        // Lose power after the guest has answered but before the person hears. The folder is available again.
        var cut = Array.FindIndex(rig.Store.Commits.ToArray(), c => c.Messages.Any(m => m.Seq == first.Seq));
        await using var next = await rig.Lost(cut, new Scripted(Rig.Provider, handsBack: false));
        var replay = (await next.Window.CallAsync(opening).WaitAsync(Patience.Token)).Reply!.Message;
        Assert.Equal((Started, answer.Subject, answer.Text), (replay.Kind, replay.Subject, replay.Text));
        Assert.Equal(guests, Assert.IsType<Value.Text>(replay.Attrs[BringAttr]).V);
        var retry = new Message(Say, answer.Subject) { Key = "retry", Request = true, Deadline = opening.Deadline,
            Body = opening.Body, Attrs = Attrs.None.With(BringAttr, guests) };
        Assert.Equal(Queued, (await next.Window.CallAsync(retry).WaitAsync(Patience.Token)).Reply?.Message.Kind);
        Assert.Equal(2, next.Record().Count(m => m.Message.Kind == Requested));
        Assert.Equal(1, Heard(next, answer.Subject, opening.Body));
    }

    static Message Opening(Rig rig) => new(Start, "window") { Key = "open", Request = true, Deadline = rig.Clock.Now.AddHours(1),
        Body = "hello", Attrs = Attrs.None.With("role", "builder").With(OthersAttr, """[{"role":"builder"}]""") };

    [Fact]
    public async Task A_restart_during_the_first_invitation_returns_the_same_chat_and_joins_each_guest_once()
    {
        await using var rig = await Rig.Open(drivers: new Scripted(Rig.Provider, handsBack: false));
        var opening = Opening(rig);
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.Finding = (_, until) => { reached.TrySetResult(); return new TaskCompletionSource<string?>().Task.WaitAsync(until); };
        var first = rig.Window.CallAsync(opening);
        await reached.Task.WaitAsync(Patience.Token);
        Assert.False(first.IsCompleted);
        var chat = Assert.Single(rig.Record(), m => m.Message.Kind == Requested).Message.Subject;
        await using var next = await rig.Restart(quit: true);
        var again = (await next.Window.CallAsync(opening).WaitAsync(Patience.Token)).Reply!.Message;
        Assert.Equal((Started, chat), (again.Kind, again.Subject));
        Assert.Null(again.Attrs[BringAttr]);
        Assert.Equal(2, next.Record().Count(m => m.Message.Kind == Requested));
    }

    [Fact]
    public async Task Stopping_an_existing_speaker_does_not_wait_for_a_guests_folder_or_the_words_behind_it()
    {
        await using var rig = await Rig.Open(drivers: new Scripted(Rig.Provider, handsBack: false));
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var folder = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.Finding = (_, until) => { reached.TrySetResult(); return folder.Task.WaitAsync(until); };
        var first = rig.Window.CallAsync(Opening(rig));
        await reached.Task.WaitAsync(Patience.Token);
        var chat = Assert.Single(rig.Record(), m => m.Message.Kind == Requested).Message.Subject;
        await rig.Until(Rig.Became(chat, SessionState.WaitingOnPerson));
        var more = rig.Call(Say, chat, "one more thing");
        try
        {
            Assert.Equal(CarriedOut, (await rig.Call(Stop, chat)).Reply?.Message.Kind);
            Assert.False(first.IsCompleted);
        }
        finally { folder.TrySetResult(null); }
        Assert.Equal(Started, (await first.WaitAsync(Patience.Token)).Reply?.Message.Kind);
        Assert.Equal(Refused, (await more).Reply?.Message.Kind);
    }

    [Fact]
    public async Task A_sleep_past_the_lease_leaves_a_group_send_one_round_and_its_sender_the_answer()
    {
        await using var rig = await Rig.Open(drivers: new Scripted(Rig.Provider, handsBack: false));
        var (chat, guest, both) = await Pair(rig);
        var release = Occupied(rig, guest);
        var words = rig.Window.CallAsync(both with { Deadline = rig.Clock.Now.AddSeconds(1) });
        await rig.Until(m => Rig.Written(Entered, chat)(m) && m.Message.Body.Contains("both"));

        await rig.SleepUntil(rig.Clock.Now + FakeClock.Lease);
        await rig.Call(Context, chat);
        try { Assert.False(words.IsCompleted); }
        finally { release.SetResult(); }

        Assert.Equal(Queued, (await words.WaitAsync(Patience.Token)).Reply?.Message.Kind);
        Assert.Equal((1, 1), (Heard(rig, chat, "both"), Heard(rig, guest, "both")));
    }

    [Fact]
    public async Task A_group_sender_can_send_again_to_only_the_recipient_that_stopped()
    {
        await using var rig = await Rig.Open(drivers: new Scripted(Rig.Provider, handsBack: false));
        var (chat, guest, both) = await Pair(rig);
        using var unit = rig.Window.BeginUnit();
        var words = unit.Call(both).Answer;
        unit.Call(new Message(Stop, guest) { Request = true, Deadline = rig.Clock.Now.AddHours(1) });
        await unit.CommitAsync();

        var answer = (await words.WaitAsync(Patience.Token)).Reply!.Message;
        Assert.Equal(Refused, answer.Kind);
        Assert.Contains("it is stopped", answer.Text);
        Assert.Equal(guest, Assert.Single(Assert.IsType<Value.Texts>(answer.Attrs[ToAttr]).V));
        Assert.Null(answer.Attrs[BringAttr]);

        await rig.Call(Resume, guest);
        var again = await rig.Window.CallAsync(both with { Key = "again", Attrs = Attrs.None.With(ToAttr, answer.Attrs[ToAttr]!) }).WaitAsync(Patience.Token);
        Assert.Equal(Queued, again.Reply!.Message.Kind);
        Assert.Equal((1, 1), (Heard(rig, chat, "both"), Heard(rig, guest, "both")));
    }

    // Each cut leaves the record as it stood after one more commit: the words are out, some have answered, all have, and the sender has not heard.
    [Theory, ClassData(typeof(Both))]
    public async Task Power_lost_at_any_point_of_a_group_send_repeats_nothing_and_still_tells_what_each_recipient_did(bool stops)
    {
        Scripted Driver() => new(Rig.Provider, handsBack: false);
        await using var rig = await Rig.Open(drivers: Driver());
        var (chat, guest, both) = await Pair(rig);
        using var unit = rig.Window.BeginUnit();
        var words = unit.Call(both).Answer;
        if (stops) unit.Call(new Message(Stop, guest) { Key = "stop", Request = true, Deadline = rig.Clock.Now.AddHours(1) });
        await unit.CommitAsync();
        var answer = (await words.WaitAsync(Patience.Token)).Reply!;
        var commits = rig.Store.Commits.ToArray();
        int At(Func<Stored, bool> which) => Array.FindIndex(commits, c => c.Messages.Any(which)) + 1;
        var (sent, told) = (At(m => m.Message.Key == "both"), At(m => m.Seq == answer.Seq));
        Assert.InRange(told - sent, 2, 40);

        for (var cut = sent; cut < told; cut++)
        {
            await using var again = await rig.Lost(cut, Driver());
            var reply = (await again.Window.CallAsync(both).WaitAsync(Patience.Token)).Reply!.Message;
            string[] missed = [.. (reply.Attrs[ToAttr] as Value.Texts)?.V ?? []];
            Assert.True((stops ? Refused : Queued) == reply.Kind, $"after {cut - sent} commits: {reply.Kind} {reply.Text}");
            Assert.Equal(stops ? new[] { guest } : [], missed);
            // Looking for a round that has not gone out must not create a phantom refusal in the record.
            Assert.DoesNotContain(again.Record(), m => m.Message.Key?.StartsWith("pass/", StringComparison.Ordinal) == true && !m.Message.Request);
            Assert.Equal((1, stops ? 0 : 1), (Heard(again, chat, "both"), Heard(again, guest, "both")));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_quit_before_every_recipient_answered_goes_on_with_the_same_round(bool joining)
    {
        await using var rig = await Rig.Open(drivers: new Scripted(Rig.Provider, handsBack: false));
        var (chat, guest, both) = await Pair(rig);
        if (joining)
        {
            // Whoever joins waits for a folder that does not answer. The others have the words by then.
            both = both with { Attrs = both.Attrs.With(BringAttr, """[{"role":"builder"}]""") };
            var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            rig.Finding = (_, until) => { reached.TrySetResult(); return new TaskCompletionSource<string?>().Task.WaitAsync(until); };
            await rig.Window.SendAdmittedAsync(both);
            await reached.Task.WaitAsync(Patience.Token);
            await rig.Until(m => Rig.Written(Entered, guest)(m) && m.Message.Body.Contains("both"));
        }
        else
        {
            var release = Occupied(rig, guest);
            await rig.Window.SendAdmittedAsync(both);
            await rig.Until(m => Rig.Written(Entered, chat)(m) && m.Message.Body.Contains("both"));
            rig.RequestStop();
            release.SetResult();
        }

        await using var next = await rig.Restart(quit: true);
        var reply = (await next.Window.CallAsync(both).WaitAsync(Patience.Token)).Reply!.Message;

        Assert.True(reply.Kind == Queued, reply.Text);
        Assert.Equal((1, 1), (Heard(next, chat, "both"), Heard(next, guest, "both")));
        Assert.Equal(joining ? 1 : 0, next.Record().Count(m => m.Message.Kind == Requested && m.Message.Subject != chat && m.Message.Subject != guest));
    }

    [Fact]
    public void A_late_hand_back_after_recovery_supersedes_the_request_to_repeat_the_cut_turn()
    {
        var act = new ActId(1, 1, "late");
        var s = new Session("s")
        {
            State = SessionState.Acting, Run = 1, Turn = 1, Turning = true, Resident = true,
            Entries = [new(1, Entry.Brief, "begin"), new(2, Entry.Message, "next", From: Person)], Waiting = [2],
        };
        s = Session.Fold(s, new SessionFact.ActIntended("s", act, ActClass.Door, Session.HandBack, "first", Catch.Decided));
        s = Machine.Recover(s, new Dictionary<string, Session>()).After(s);
        Assert.True(s.Continuing);
        s = Session.Fold(s, new SessionFact.ActEnded("s", act, ActEnd.Done, new(s.NextNumber, Entry.ActResult, "ok")));
        s = Machine.Recover(s, new Dictionary<string, Session>()).After(s);
        Assert.Equal(["next"], s.Waiting.Select(n => s.EntryAt(n).Text));
    }

    [Fact]
    public void Recovery_keeps_the_result_and_only_the_unstarted_message()
    {
        var s = new Session("s")
        {
            State = SessionState.Working, Run = 1, Turn = 1, Turning = true, Resident = true, Result = "first",
            Entries = [new(1, Entry.Brief, "begin"), new(2, Entry.Message, "next", From: Person)], Waiting = [2],
        };
        var resumed = Machine.Recover(s, new Dictionary<string, Session>()).After(s);
        Assert.Null(resumed.Result);
        Assert.False(resumed.NeedsContinuation);
        Assert.Equal(["next"], resumed.Waiting.Select(n => resumed.EntryAt(n).Text));
        Assert.Equal("first", resumed.Entries.Single(e => e.Kind == Entry.Said).Text);
        Assert.Empty(Machine.Recover(resumed, new Dictionary<string, Session>()).Written);
    }

    [Theory]
    [ClassData(typeof(Both))]
    public async Task Handing_back_keeps_each_result_and_runs_the_remaining_messages_in_the_same_conversation(bool leased)
    {
        var go = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var count = 0;
        var agent = new Scripted(Rig.Provider, go.Task) { HandBackText = () => $"result {++count}" };
        await using var rig = await Rig.Open(drivers: agent);
        var start = rig.Starting("begin", folder: "/agent-home/copies/copy");
        var id = leased ? (await rig.Work.CallAsync(start with { Attrs = start.Attrs.With("lease", "copy") })
            .WaitAsync(Patience.Token)).Reply!.Message.Subject : await rig.Running("begin");
        if (leased) await rig.Ran(id, 1);
        await rig.Call(Say, id, "withdraw this");
        var number = Rig.Body(rig.Record().Last(Rig.Written(Entered, id)))["entry"]!["n"]!.GetValue<int>();
        await rig.Window.CallAsync(new Message(Unsay, id)
            { Request = true, Deadline = rig.Clock.Now.AddHours(1), Attrs = Attrs.None.With(EntryAttr, number) }).WaitAsync(Patience.Token);
        await rig.Call(Say, id, "replacement");
        await rig.Call(Say, id, "one more");
        go.SetResult();

        var read = await rig.Until(Rig.Written(Closed, id));
        // Whoever returns to somebody is told beside each further message that a new result is due.
        Assert.Equal(["begin", "replacement", "one more"], agent.Turns.Select(t => t.Input.Text.Split("\n\n[")[0]));
        Assert.Equal(leased ? 2 : 0, agent.Turns.Count(t => t.Input.Text.Contains("hand back the full current result", StringComparison.Ordinal)));
        Assert.Single(agent.Starts);
        Assert.Equal(["result 1", "result 2"], read.Where(Rig.Written(Entered, id)).Select(m => Rig.Body(m)["entry"]!)
            .Where(e => e["kind"]!.ToString() == Entry.Said && e["text"]!.ToString() != Scripted.Said).Select(e => e["text"]!.ToString()));
        Assert.Equal("result 3", Rig.Body(read.Single(Rig.Written(Closed, id)))["result"]!.ToString());
    }

    [Fact]
    public void A_message_requires_a_sender_on_input_and_replay()
    {
        Assert.Throws<System.Text.Json.JsonException>(() => SessionFact.Read(new(Entered, "s")
        {
            Body = """{"session":"s","entry":{"n":3,"kind":"message","text":"go"}}""",
        }));
        Assert.Throws<System.Text.Json.JsonException>(() => new Entry(3, Entry.Message, "go"));
        Assert.Throws<System.Text.Json.JsonException>(() => new Verb.Say("go", ""));
    }

    [Fact]
    public async Task A_waiting_message_keeps_its_picture_while_the_person_rewords_it_and_puts_another_ahead()
    {
        var builder = WaitFixture.Held();
        await using var rig = await Rig.Open(new Policy(Rig.Ending), builder);
        var id = await rig.Running();
        var (folder, picture) = (Hal.FilePath.Parse(Rig.Home) / "attachments/1", (byte[])[0x89, 0x50, 0x4E, 0x47, 1]);
        await rig.Files.CreateFolderAsync(folder);
        await rig.Files.WriteWholeAsync(folder / "roof.png", picture);
        await rig.Files.CreateFolderAsync(Hal.FilePath.Parse(builder.Starts.Single().Folder));
        async Task<string> Press(string kind, string body, Attrs attrs) => (await rig.Window.CallAsync(new Message(kind, id)
            { Request = true, Deadline = rig.Clock.Now.AddHours(1), Body = body, Attrs = attrs }).WaitAsync(Patience.Token)).Reply!.Message.Kind;
        Attrs Number(string text) => Attrs.None.With(EntryAttr, rig.Record().Where(Rig.Written(Entered, id)).Select(m => Rig.Body(m)["entry"]!)
            .Single(e => e["text"]!.ToString() == text)["n"]!.GetValue<int>());

        await Press(Say, "look here", Attrs.None.With(FilesAttr, """[{"name":"roof.png","path":"attachments/1/roof.png","bytes":5,"type":"image/png"}]"""));
        await Press(Say, "first this", Attrs.None);
        Assert.Equal(CarriedOut, await Press(Revise, "look at the roof", Number("look here")));
        Assert.Equal(CarriedOut, await Press(Advance, "", Number("first this")));

        // A message in the queue starts the next turn at once, so the session never waits for the person between them.
        builder.Current.Text("one");
        builder.Current.End("yielded");
        Assert.Equal("first this", (await rig.Input(id, 2, builder)).Text);
        Assert.Equal(Refused, await Press(Unsay, "", Number("first this")));
        builder.Current.Text("two");
        builder.Current.End("yielded");
        var last = await rig.Input(id, 3, builder);
        Assert.StartsWith("look at the roof\n[file roof.png] .daoris/attachments/1/roof.png\n", last.Text);
        Assert.Equal(picture, Assert.Single(last.Images!).Bytes.ToArray());
    }

    [Theory, ClassData(typeof(Both))]
    public async Task A_queued_writer_survives_replay_and_a_stopped_writer_must_claim_again(bool foldsCase)
    {
        var store = new Rig.Recorded { Folders = foldsCase ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal };
        await using var rig = await Rig.Open(store, Rig.Machine(), new Policy(Rig.Ending), [WaitFixture.Held()]);
        rig.Load.MemoryAvailable = 0;
        await rig.Start("occupy the place", folder: foldsCase ? "/work/other" : "/work/Copy", until: SessionState.Working);
        var (first, _) = await rig.Start("build", folder: "/work/copy", until: SessionState.Queued);
        await using var next = await rig.Restart();
        var start = next.Starting("review", folder: foldsCase ? " /work//Copy/ " : " /work//copy/ ");
        var conflict = (await next.Window.CallAsync(start).WaitAsync(Patience.Token)).Reply!.Message;
        Assert.Equal(Refused, conflict.Kind);
        Assert.Contains(first, conflict.Text);
        await next.Call(Stop, first);
        var (second, _) = await next.Start("review", folder: foldsCase ? "/work/Copy" : "/work/copy");
        var resume = (await next.Call(Resume, first)).Reply!.Message;
        Assert.Equal(Refused, resume.Kind);
        Assert.Contains(second, resume.Text);
        await next.Call(Stop, second);
        Assert.Equal(CarriedOut, (await next.Call(Resume, first)).Reply?.Message.Kind);
    }

    [Fact]
    public async Task A_start_cannot_pass_a_resume_still_preparing_its_attempt()
    {
        await using var rig = await Rig.Open(drivers: WaitFixture.Held());
        var (id, _) = await rig.Start("build", folder: "/work", until: SessionState.Working);
        await rig.Call(Stop, id);
        var preparing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.Attached = _ => { preparing.TrySetResult(); return release.Task; };
        var resume = rig.Call(Resume, id);
        try
        {
            await preparing.Task.WaitAsync(Patience.Token);
            var answer = await rig.Window.CallAsync(rig.Starting("race", folder: "/work")).WaitAsync(Patience.Token);
            Assert.Equal(Refused, answer.Reply?.Message.Kind);
            Assert.Contains(id, answer.Reply!.Message.Text);
        }
        finally { release.TrySetResult(); }
        Assert.Equal(CarriedOut, (await resume).Reply?.Message.Kind);
    }

    static async Task<long> StartedStop(Microkernel kernel, FakeClock clock, TimeSpan lease, string key)
    {
        var runtime = kernel.Attach(kernel.Members[2]);
        await runtime.DeclareAndJoinAsync(Requests, Served, int.MaxValue, lease, startAtCommit: true);
        var seq = (await kernel.Attach(kernel.Members[3]).SendAdmittedAsync(new(Stop, "s")
            { Request = true, Key = key, Deadline = clock.Now + FakeClock.Lease })).Seq;
        using var unit = runtime.BeginUnit();
        unit.Start((await runtime.ReadAsync().WaitAsync(Patience.Token))!.Receipt);
        await unit.CommitAsync().WaitAsync(Patience.Token);
        return seq;
    }

    sealed class NeedsTool : IDriver
    {
        public Card Describe() => new(Rig.Provider) { Models = [new("m", 1)], Seeding = Seeding.Plain, LaunchVariables = ["TOOL"] };
        public Task<IRun> Open(RunStart start, IRunSink sink, IMachine machine, CancellationToken ct) => throw new NotSupportedException();
    }

    [Theory]
    [InlineData(StringComparison.OrdinalIgnoreCase, new string[0])]
    [InlineData(StringComparison.Ordinal, new[] { "TOOL" })]
    public async Task A_launch_variable_counts_as_set_only_under_a_name_the_system_takes_for_it(StringComparison names, string[] missing)
    {
        var clock = new FakeClock();
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Host.Wiring.Core.Charter, FakeClock.Retry, FakeClock.Lease);
        using var claim = await RuntimeService.ClaimAsync(kernel.Attach(kernel.Members[2]), Rig.Home, (id, _) => new(kernel.Attach(id)), [new NeedsTool()],
            new(Rig.Ending), new(FakeClock.Lease, FakeClock.Lease, FakeClock.Lease), clock, StringComparer.FromComparison(names));
        var given = new Given(null, Harness.Full, ImmutableSortedDictionary<string, Door>.Empty, ImmutableSortedDictionary<string, string>.Empty.Add("Tool", "/tools/one"),
            new(Rig.Provider, "m"), ImmutableSortedDictionary<string, string>.Empty, "", "r");

        Assert.Equal(missing, claim.CheckLaunch(given)!.MissingVariables);
    }

    [Theory, ClassData(typeof(Both))]
    public async Task A_claim_drops_only_holds_expired_when_the_resume_was_judged(bool denied)
    {
        var clock = new FakeClock();
        using var store = new Rig.Recorded();
        var charter = Host.Wiring.Core.Charter;
        Microkernel Boot() => Microkernel.Open(store, clock, charter, FakeClock.Retry, FakeClock.Lease);
        long old, live;
        await using (var first = Boot()) old = await StartedStop(first, clock, FakeClock.Retry, "old");
        await using (var second = Boot()) live = await StartedStop(second, clock, FakeClock.Lease, "live");
        if (denied) charter = charter with
        {
            Rules = charter.Rules.Add(new(0, Effect.Deny, new(Kinds.TakeResume, [new("msg.seq", Op.Eq, Value.Of(old))]))),
        };
        await using var next = Boot();
        var reader = next.Attach(next.Members[2]);
        // A slow refusal can reach the caller after the old lease, even on a real denial.
        if (denied) store.Wrote = m => { if (m.Message.Kind == Kinds.TakeResume) clock.Now += FakeClock.Retry; };
        else clock.Now += FakeClock.Retry;
        var lease = FakeClock.Lease / 2;
        var start = RuntimeService.ClaimAsync(reader, Rig.Home, (id, _) => new(next.Attach(id)), [], new(Rig.Ending), new(lease, lease, lease), clock, StringComparer.Ordinal);
        if (denied)
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => start.WaitAsync(Patience.Token));
            return;
        }
        using var claim = await start.WaitAsync(Patience.Token);
        Assert.Equal(Kinds.Interrupted, store.Ending(old)?.Word);
        var resumed = Assert.Single(store.Load().Takes);
        Assert.Equal((live, reader.Consumer, clock.Now + lease), (resumed.Seq, resumed.Taker, resumed.Until));
    }

    [Theory, ClassData(typeof(Both))]
    public async Task A_failed_or_overdue_start_releases_its_renewals_while_the_kernel_lives(bool stalls)
    {
        var clock = new FakeClock();
        var lease = FakeClock.Retry;
        using var store = new SqliteStore(":memory:");
        Microkernel Boot() => Microkernel.Open(store, clock, Host.Wiring.Core.Charter, FakeClock.Retry, FakeClock.Lease);
        long seq;
        await using (var first = Boot()) seq = await StartedStop(first, clock, lease, "stop");
        await using var next = Boot();
        var reader = next.Attach(next.Members[2]);
        var duplicate = new Scripted(Rig.Provider);
        var start = RuntimeService.ClaimAsync(reader, Rig.Home, (id, _) => new(next.Attach(id)), stalls ? [] : [duplicate, duplicate],
            new(Rig.Ending), new(lease, lease, lease), clock, StringComparer.Ordinal);
        if (!stalls) await Assert.ThrowsAsync<ArgumentException>(() => start);
        using var claim = stalls ? await start.WaitAsync(Patience.Token) : null;
        for (var i = 0; i < 5; i++)
        {
            clock.Now += lease / 2;
            await reader.SendAdmittedAsync(new("tick", "s")).WaitAsync(Patience.Token);
        }
        if (stalls) Assert.True(claim!.Starting.IsCancellationRequested);
        Assert.Equal(Kinds.Interrupted, store.Ending(seq)?.Word);
    }

    [Theory]
    [InlineData(Became, Stop)]
    [InlineData(Entered, Say)]
    [InlineData(Refused, Resume)]
    public async Task Loss_during_a_verb_write_keeps_the_hand_and_the_queue(string write, string verb)
    {
        await using var rig = await Rig.Open(drivers: WaitFixture.Held());
        var id = await rig.Running("work");
        rig.Store.FailOnce(write, new Rig.Recorded.Busy());
        var first = rig.Call(verb, id, "first");
        await rig.Clock.UntilWaiting(rig.Clock.Now + rig.Backoff, Patience.Token);
        var next = rig.Call(Say, id, "next");
        await rig.Call(Context, id);
        rig.Service.LifeOf(id)!.Cancel();

        var last = (await next).Reply!;
        var original = rig.Record().First(Rig.Written(verb, id));
        Assert.Contains(rig.Record(), m => m.Message.Re == original.Seq && m.Seq < last.Seq && m.Message.Kind is Refused or CarriedOut or Queued);
        var answer = (await first).Reply!.Message;
        if (verb == Resume) Assert.Contains("not stopped", answer.Text);
        else Assert.Equal(verb == Say ? Queued : CarriedOut, answer.Kind);
        if (verb == Stop) Assert.Contains("it is stopped", last.Message.Text);
        else Assert.Equal(Queued, last.Message.Kind);
    }

    [Theory, ClassData(typeof(Both))]
    public async Task A_committed_stop_is_renewed_while_replay_reads_history(bool slowResume)
    {
        await using var rig = await Rig.Open(new Rig.Recorded(), Rig.Machine(), null, [deaf], runtimeLease: FakeClock.Lease / 8);
        var id = await rig.Running("work");
        var stop = await rig.Window.SendAdmittedAsync(new Message(Stop, id)
            { Request = true, Key = "halt", Deadline = rig.Clock.Now + Rig.Ending });
        await deaf.Interrupted.WaitAsync(Patience.Token);
        var spent = slowResume ? FakeClock.Lease / 4 : TimeSpan.Zero;
        rig.Store.Wrote = row =>
        {
            // Committing the new declaration can take longer than the previous hold.
            if (row.Message is { Subject: Requests, Kind: Kinds.GroupCreate }) rig.Clock.Now += spent;
            if (row.Message is { Subject: "runtime.facts", Kind: Kinds.GroupCreate or Kinds.GroupLeave })
                rig.Clock.Now += FakeClock.Lease / 2 - (row.Message.Kind == Kinds.GroupCreate ? spent : TimeSpan.Zero);
        };
        await using var again = await rig.Restart().WaitAsync(Patience.Token);
        Assert.Equal(CarriedOut, again.Store.Ending(stop.Seq)?.Reply?.Message.Kind);
    }

    [Fact]
    public async Task An_expired_close_recovers_the_stop_on_its_original_receipt_then_admits_the_queue()
    {
        var policy = new Policy(Rig.Ending);
        await using var rig = await Rig.Open(new Rig.Recorded(), Rig.Machine(), policy, [WaitFixture.Held()],
            runtimeLease: policy.Backoff * 1.5);
        rig.Load.MemoryAvailable = 0;
        var id = await rig.Running("first");
        var (next, _) = await rig.Start("next", until: SessionState.Queued);
        var attempts = 0;
        rig.Store.Writing = c =>
        {
            if (c.Messages.Any(Rig.Written(RunClosed, id)) && ++attempts <= 2) throw new Rig.Recorded.Busy();
        };
        var stop = rig.Window.CallAsync(new Message(Stop, id) { Key = "stop", Request = true, Deadline = rig.Clock.Now + FakeClock.Lease });
        await rig.Advance(policy.Backoff, stop);
        await rig.Ran(next, 1);
        var record = rig.Record();
        Assert.Single(record, Rig.Written(RunClosed, id).Invoke);
        Assert.DoesNotContain(record, m => m.Message.Kind is Closed or Kinds.TakeResume);
        Assert.Equal(CarriedOut, (await stop.WaitAsync(Patience.Token)).Reply?.Message.Kind);
    }

    [Fact]
    public async Task A_second_loss_without_progress_ends_the_runtime()
    {
        var policy = new Policy(Rig.Ending);
        await using var rig = await Rig.Open(new Rig.Recorded(), Rig.Machine(), policy, [], runtimeLease: policy.Backoff);
        var attempts = 0;
        rig.Store.Writing = changes =>
        {
            if (!changes.Messages.Any(m => m.Message.Kind == ConfigurationService.Prepare)) return;
            if (++attempts <= 2) throw new Rig.Recorded.Busy();
        };
        var (id, _) = await rig.Start("build");
        Assert.IsType<RecordWrites.Expired>((await rig.ExpectRestart()).InnerException);
        Assert.Equal(2, attempts);
        await using var again = await rig.Restart(quit: true);
        await again.Ran(id, 1);
    }

    [Theory, ClassData(typeof(Both))]
    public async Task Two_sessions_share_one_recovery_in_the_runtime_lease(bool elapsed)
    {
        await using var rig = await Rig.Open(drivers: WaitFixture.Held());
        var (first, _) = await rig.Start("first");
        var (second, _) = await rig.Start("second");
        await rig.Ran(first, 1);
        await rig.Ran(second, 1);
        rig.Service.LifeOf(first)!.Cancel();
        await rig.Ran(first, 2);
        if (elapsed) rig.Clock.Now += FakeClock.Lease;
        rig.Service.LifeOf(second)!.Cancel();
        if (elapsed) await rig.Ran(second, 2).WaitAsync(TimeSpan.FromSeconds(10));
        else Assert.IsAssignableFrom<OperationCanceledException>((await rig.ExpectRestart()).InnerException);
    }

    [Fact]
    public async Task A_restart_is_still_told_when_the_runtime_cannot_leave_its_group_in_time()
    {
        var policy = new Policy(Rig.Ending);
        await using var rig = await Rig.Open(new Rig.Recorded(), Rig.Machine(), policy, [WaitFixture.Held()], runtimeLease: policy.Backoff);
        var id = await rig.Running();
        rig.Service.LifeOf(id)!.Cancel();
        await rig.Ran(id, 2);
        rig.Store.FailOnce(Kinds.GroupLeave, new Rig.Recorded.Busy());
        rig.Service.LifeOf(id)!.Cancel();
        await rig.ExpectRestart();
    }

    [Fact]
    public async Task Shutdown_returns_a_racing_start_to_the_next_runtime()
    {
        await using var rig = await Rig.Open();
        rig.Store.Taken = take => { if (take.Taker == rig.Runtime && take.Request) rig.RequestStop(); };
        var start = await rig.Window.SendAdmittedAsync(rig.Starting("next"));
        await rig.RuntimeEnded;
        Assert.Contains(rig.Store.Load().Requests, r => r.Seq == start.Seq && !r.Taken);
    }

    readonly Scripted deaf = new(Rig.Provider, new TaskCompletionSource().Task, Scripted.Deaf);

    async Task<(string Id, Task<Answer> Pending)> Holding(Rig rig, string verb, bool queued = false)
    {
        var id = await rig.Running("build it");
        if (queued) Assert.Equal(Queued, (await rig.Call(Say, id, "go on")).Reply?.Message.Kind);
        var pending = rig.Call(verb, id);
        await deaf.Interrupted.WaitAsync(Patience.Token);
        var request = rig.Record().Single(Rig.Written(verb, id));
        Assert.True(Assert.Single(rig.Store.Load().Takes, t => t.Seq == request.Seq).Started);
        return (id, pending);
    }

    [Fact]
    public async Task A_stop_whose_first_fact_is_denied_is_still_carried_out()
    {
        var clock = new FakeClock();
        var at = clock.Now + Rig.Ending;
        var store = new Rig.Recorded { Deny = Became, DenyWhen = [new("now", Op.Eq, Value.Of(at.ToUnixTimeMilliseconds()))] };
        await using var rig = await Rig.Open(store, Rig.Machine(), null, [deaf], clock: clock);
        var id = await rig.Running();
        clock.Now = at;
        store.Wrote = m => { if (Rig.Became(id, SessionState.Stopping)(m)) clock.Now += Rig.Ending; };

        Assert.Equal(CarriedOut, (await rig.Call(Stop, id)).Reply?.Message.Kind);
        await rig.Until(Rig.Became(id, SessionState.Stopped));
        Assert.DoesNotContain(rig.Record(), Rig.Written(Closed, id).Invoke);
    }

    [Fact]
    public async Task A_failed_refusal_is_never_submitted_again_or_credited_with_an_earlier_stop()
    {
        await using var rig = await Rig.Open(drivers: deaf);
        var (id, pending) = await Holding(rig, Stop);
        await rig.Advance(Rig.Ending);
        await pending;
        rig.Store.FailOnce(Refused, new InvalidOperationException("permanent"));
        var sent = await rig.Window.SendAdmittedAsync(new Message(Stop, id) { Request = true, Deadline = rig.Clock.Now + Rig.Ending });
        Assert.Equal(CarriedOut, (await rig.Call(Resume, id)).Reply?.Message.Kind);
        Assert.Null(rig.Store.Ending(sent.Seq));
    }

    [Fact]
    public async Task A_direct_keyed_stop_is_refused_before_it_can_change_the_session()
    {
        await using var rig = await Rig.Open(drivers: new Scripted(Rig.Provider, handsBack: false));
        var (id, _) = await rig.Start("build", until: SessionState.WaitingOnPerson);
        var stop = new Message(Stop, id) { About = rig.Runtime, Key = "stop", Request = true, Deadline = rig.Clock.Now + Rig.Ending };

        var answer = await rig.Window.CallAsync(stop).WaitAsync(Patience.Token);

        Assert.Equal(Refused, answer.Reply?.Message.Kind);
        Assert.DoesNotContain(rig.Record(), Rig.Became(id, SessionState.Stopped).Invoke);
    }

    [Fact]
    public async Task Replay_refuses_an_unfinished_interrupt_under_the_same_key()
    {
        await using var rig = await Rig.Open(drivers: deaf);
        var id = await rig.Running();
        var verb = new Message(Interrupt, id) { Key = "verb", Request = true, Deadline = rig.Clock.Now + Rig.Ending };
        var sent = await rig.Window.SendAdmittedAsync(verb);
        await deaf.Interrupted.WaitAsync(Patience.Token);
        await using var again = await rig.Restart();
        var replay = await again.Window.CallAsync(verb).WaitAsync(Patience.Token);
        Assert.Equal((sent.Seq, Refused), (replay.Seq, replay.Reply?.Message.Kind));
    }

    [Fact]
    public async Task Withdrawing_a_busy_refusal_for_an_absent_session_leaves_the_runtime_serving()
    {
        await using var rig = await Rig.Open();
        rig.Store.FailOnce(Refused, new Rig.Recorded.Busy());
        using var cancel = new CancellationTokenSource();
        var verb = rig.Window.CallAsync(new Message(Stop, "absent") { Request = true, Deadline = rig.Clock.Now + Rig.Ending }, cancel: cancel.Token);
        await rig.Clock.UntilWaiting(rig.Clock.Now + rig.Backoff, Patience.Token);
        cancel.Cancel();
        Assert.Equal(Kinds.Ended, (await verb.WaitAsync(Patience.Token)).Word);

        var next = rig.Call(Stop, "absent");
        await await Task.WhenAny(next, rig.RuntimeEnded).WaitAsync(Patience.Token);
        Assert.Equal(Refused, (await next).Reply?.Message.Kind);
    }

    [Fact]
    public async Task Shutdown_retries_a_busy_refusal_before_leaving_the_queued_verb()
    {
        await using var rig = await Rig.Open(drivers: deaf);
        var (id, _) = await Holding(rig, Stop);
        var left = await rig.Window.SendAdmittedAsync(new Message(Say, id) { Request = true, Deadline = rig.Clock.Now + Rig.Ending });
        await rig.Call(Context, id);
        rig.Store.FailOnce(Refused, new Rig.Recorded.Busy());
        var stopped = rig.Stop();
        // The kernel can batch the group leave with the refusal. Each writer arms its own retry.
        for (var i = 0; i < 2; i++)
        {
            var due = rig.Clock.Now + rig.Backoff;
            if (await Task.WhenAny(stopped, rig.Clock.UntilWaiting(due, Patience.Token)).WaitAsync(Patience.Token) == stopped) break;
            rig.Clock.Now = due;
        }
        await stopped;
        var reply = rig.Store.Ending(left.Seq)?.Reply?.Message;
        Assert.NotNull(reply);
        Assert.Equal(Refused, reply.Kind);
        Assert.Contains("the runtime is stopping", reply.Text);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task A_message_said_is_one_entry_and_becomes_the_next_input_unless_taken_mid_turn(bool midTurn, bool missed)
    {
        var hold = new TaskCompletionSource();
        var driver = new Scripted(Rig.Provider, hold.Task, missed ? Scripted.Missed : null, handsBack: false, midTurn: midTurn);
        await using var rig = await Rig.Open(drivers: driver);
        var (id, _) = await rig.Start("build it");
        await rig.Until(Rig.Written(TurnStarted, id));

        var answer = await rig.Call(Say, id, "and test it");
        if (midTurn) await rig.Until(Rig.Written(missed ? Deferred : Taken, id));
        hold.SetResult();

        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));
        var said = rig.Record().Single(m => Rig.Written(Entered, id)(m) && Rig.Body(m)["entry"]!["kind"]!.GetValue<string>() == Entry.Message);
        Assert.Equal((Queued, true), (answer.Reply?.Message.Kind, said.Seq < answer.Reply!.Seq));
        Assert.Equal("person", Rig.Body(said)["entry"]!["from"]?.ToString());
        var taken = midTurn && !missed;
        string[] inputs = taken ? ["build it"] : ["build it", "and test it"], heard = taken ? ["and test it"] : [];
        Assert.Equal(inputs, driver.Turns.Select(t => t.Input.Text));
        Assert.Equal(heard, driver.Heard.Select(e => e.Text));
        var entries = Rig.Body((await rig.Call(Context, id)).Reply!)["entries"]!.AsArray();
        Assert.Single(entries, e => e!["text"]!.GetValue<string>() == "and test it");
    }

    [Theory, ClassData(typeof(Both))]
    public async Task The_sender_names_the_message_in_the_record_the_live_input_and_the_seed(bool midTurn)
    {
        var hold = new TaskCompletionSource();
        var driver = new Scripted(Rig.Provider, hold.Task, handsBack: false, midTurn: midTurn);
        await using var rig = await Rig.Open(drivers: driver);
        var id = await rig.Running();
        var other = midTurn ? null : await rig.Running("other");
        var sender = other is null ? rig.HalHandle : (await rig.Service.AttemptAsync(other).WaitAsync(Patience.Token))!.Agent;
        var from = other is null ? "service:hal" : $"session:{other}";
        const string body = """{"from":"person","text":"test it"}""";
        var request = new Message(Say, id)
        {
            Request = true, Deadline = rig.Clock.Now + Rig.Ending, Body = body, Attrs = Attrs.None.With("from", "person"),
        };
        await sender.CallAsync(request).WaitAsync(Patience.Token);
        if (midTurn) await rig.Until(Rig.Written(Taken, id));
        hold.SetResult();
        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));
        var fact = rig.Record().Single(m => Rig.Written(Entered, id)(m) && Rig.Body(m)["entry"]!["text"]?.ToString() == body);
        Assert.Equal(from, Rig.Body(fact)["entry"]!["from"]?.ToString());
        var live = midTurn ? driver.Heard.Single() : driver.Turns.Last().Input;
        var labelled = $"[from {from}]\n{body}";
        Assert.Equal(labelled, live.Text);
        var entry = Assert.IsType<SessionFact.Entered>(SessionFact.Read(fact.Message)).Entry;
        Assert.Equal($"[{Entry.Message}]\n{labelled}", Window.Assemble([entry with { N = 1 }], [1]).Plain());
        var context = Rig.Body((await rig.Call(Context, id)).Reply!)["entries"]!.AsArray();
        Assert.Equal(from, context.Single(e => e!["text"]?.ToString() == body)!["author"]?.ToString());
    }

    // A service brings a session what someone else said about its work. Its agent is told whose words they are and who brought them;
    // anyone but a service who names another author speaks for itself.
    [Theory]
    [InlineData("work", "session:7", "[from session:7, passed on by service:work]\n", "session:7")]
    [InlineData("work", Person, "[from person, passed on by service:work]\n", Person)]
    [InlineData("window", "session:7", "", Person)]
    public async Task Words_a_service_passes_on_carry_their_author(string sender, string author, string label, string named)
    {
        var driver = new Scripted(Rig.Provider, handsBack: false);
        await using var rig = await Rig.Open(drivers: driver);
        var (id, _) = await rig.Start("build it", until: SessionState.WaitingOnPerson);
        var say = new Message(Say, id) { Request = true, Deadline = rig.Clock.Now + Rig.Ending, Body = "Only if it rains.", Attrs = Attrs.None.With("author", author) };
        await (sender == "work" ? rig.Work : rig.Window).CallAsync(say).WaitAsync(Patience.Token);
        await rig.Ran(id, 2);
        Assert.Equal(label + say.Body, driver.Turns.Last().Input.Text);
        var entry = Rig.Body((await rig.Call(Context, id)).Reply!)["entries"]!.AsArray().Single(e => e!["text"]?.ToString() == say.Body)!;
        Assert.Equal((named, label.Length > 0 ? "service:work" : null), (entry["author"]?.ToString(), entry["via"]?.ToString()));
    }

    [Fact]
    public async Task A_permitted_sender_with_an_empty_session_is_named_by_consumer()
    {
        await using var rig = await Rig.Open(drivers: WaitFixture.Held());
        var id = await rig.Running();
        var open = ConfigurationService.OpenConsumer("sender", Attrs.None.With("kind", "helper").With("session", ""));
        var made = await rig.Window.CallAsync(open).WaitAsync(Patience.Token);
        await using var sender = rig.Attach(made.Made!.Value);
        var say = new Message(Say, id) { Request = true, Deadline = rig.Clock.Now + Rig.Ending, Body = "check" };
        Assert.Equal(Queued, (await sender.CallAsync(say).WaitAsync(Patience.Token)).Reply?.Message.Kind);
        var waiting = Rig.Body((await rig.Call(Context, id)).Reply!)["waiting"]!.AsArray();
        Assert.Equal($"consumer:{sender.Consumer}", Assert.Single(waiting)!["author"]?.ToString());
    }

    [Theory, ClassData(typeof(Both))]
    public async Task Stop_cancels_an_open_in_the_same_life_and_gives_its_place_to_the_queue(bool late)
    {
        var opening = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var launch = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var driver = new Scripted("held", breaks: late ? Scripted.Late : null, opened: (_, _) => opening.SetResult(), launch: launch.Task);
        await using var rig = await Rig.Open(new Policy(Rig.Ending), driver, new Scripted(Rig.Provider));
        rig.Load.MemoryAvailable = 0;
        var (id, _) = await rig.Start("first", new Cast("held"));
        await opening.Task.WaitAsync(Patience.Token);
        var (next, _) = await rig.Start("next", until: SessionState.Queued);

        var stopping = rig.Call(Stop, id);
        try
        {
            if (late) await rig.Advance(Rig.Ending);
            Assert.Equal(CarriedOut, (await stopping).Reply?.Message.Kind);
            await rig.Until(Rig.Became(next, SessionState.Done));
        }
        finally { launch.TrySetResult(); }

        if (late) await driver.Disposed.Task.WaitAsync(Patience.Token);
        Assert.DoesNotContain(rig.Record(), Rig.Written(RunOpened, id).Invoke);
        Assert.True(driver.Opening.IsCancellationRequested);
    }

    [Fact]
    public async Task A_stop_closes_the_run_at_its_bound_even_while_the_driver_blocks_in_interrupt()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        deaf.Interrupting = () => release.Task;
        await using var rig = await Rig.Open(drivers: deaf);
        var (id, stopping) = await Holding(rig, Stop);
        var released = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.Store.Wrote = row => { if (row.Message.Kind == ConfigurationService.Released) released.TrySetResult(); };

        Answer answer;
        try
        {
            await rig.Clock.UntilWaiting(rig.Clock.Now + Rig.Ending, Patience.Token);
            Assert.Equal(rig.Clock.Now + Rig.Ending, rig.Clock.NextDue);
            rig.Clock.Now += Rig.Ending;
            answer = await stopping.WaitAsync(TimeSpan.FromSeconds(10));
        }
        finally { release.TrySetResult(); }
        await released.Task.WaitAsync(Patience.Token);
        var record = rig.Record();
        var ended = record.Single(Rig.Written(TurnEnded, id));
        Stored[] order = [ended, record.Single(Rig.Written(RunClosed, id)), record.Single(Rig.Became(id, SessionState.Stopped)),
            answer.Reply!, record.Single(m => m.Message.Kind == ConfigurationService.Released)];
        Assert.Equal((CarriedOut, "interrupted"), (answer.Reply?.Message.Kind, Rig.Body(ended)["reason"]!.GetValue<string>()));
        Assert.Equal(order.Select(m => m.Seq).Order(), order.Select(m => m.Seq));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public async Task An_overdue_or_refused_interrupt_closes_only_the_run_and_the_next_message_opens_another(bool refused, bool queued)
    {
        await using var rig = await Rig.Open(drivers: deaf);
        var (id, interrupt) = await Holding(rig, Interrupt, queued);

        if (refused) deaf.Current.Report(new Report.RunEnded("cannot interrupt", 1));
        else
        {
            foreach (var part in Scripted.Parts) deaf.Current.Report(new Report.Partial(1, part));
            await rig.Advance(Rig.Ending);
        }

        var answer = await interrupt;
        Assert.Equal(CarriedOut, answer.Reply?.Message.Kind);
        await deaf.Disposed.Task.WaitAsync(Patience.Token);
        await rig.Until(Rig.Written(RunClosed, id));
        if (!queued) await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));
        var record = rig.Record();
        var ended = record.Single(Rig.Written(TurnEnded, id));
        Assert.Equal("interrupted", Rig.Body(ended)["reason"]!.GetValue<string>());
        Assert.True(ended.Seq < answer.Reply!.Seq);
        var closed = Assert.Single(record, Rig.Written(RunClosed, id).Invoke);
        Assert.Equal(refused ? 1 : 0, Rig.Body(closed)["exit"]?.GetValue<int>());
        Assert.DoesNotContain(record, Rig.Became(id, SessionState.Stopped).Invoke);
        if (!queued)
        {
            Assert.Contains(record, Rig.Became(id, SessionState.WaitingOnPerson).Invoke);
            Assert.Equal(Queued, (await rig.Call(Say, id, "go on")).Reply?.Message.Kind);
        }
        await rig.Until(m => Rig.Written(TurnRan, id)(m) && m.Seq > answer.Reply.Seq);
        Assert.Equal(2, deaf.Starts.Count);
        Assert.Equal("go on", deaf.Turns.Last().Input.Text);
        if (!refused) Assert.Equal(Scripted.Said, Assert.Single(deaf.Starts.Last().Window, e => e.Kind == Entry.Partial).Text);
    }

    [Theory, ClassData(typeof(Both))]
    public async Task A_stop_waits_behind_the_interrupt_and_both_keep_their_takes(bool pastLease)
    {
        await using var rig = await Rig.Open(new Policy(pastLease ? FakeClock.Lease * 2 : Rig.Ending), deaf);
        var (id, interrupt) = await Holding(rig, Interrupt);
        var stop = rig.Call(Stop, id);
        await rig.Call(Context, id);
        if (pastLease)
        {
            await rig.PastLease(id, FakeClock.Lease);
            deaf.Current.End("interrupted");
        }
        else await rig.Advance(Rig.Ending);

        var (first, second) = (await interrupt, await stop);
        Assert.Equal((CarriedOut, CarriedOut), (first.Reply?.Message.Kind, second.Reply?.Message.Kind));
        var stopped = rig.Record().Single(Rig.Became(id, SessionState.Stopped));
        Assert.True(first.Reply!.Seq < stopped.Seq && stopped.Seq < second.Reply!.Seq);
    }

    [Fact]
    public async Task Timely_interrupts_keep_the_run_and_only_unfinished_text_becomes_partial()
    {
        var driver = new Scripted(Rig.Provider, new TaskCompletionSource().Task);
        await using var rig = await Rig.Open(drivers: driver);
        var id = await rig.Running("build it");
        foreach (var part in Scripted.Parts) driver.Current.Report(new Report.Partial(1, part));
        await rig.Call(Say, id, "go on");
        var answer = await rig.Call(Interrupt, id);
        Assert.Equal(CarriedOut, answer.Reply?.Message.Kind);
        await rig.Ran(id, 2);

        driver.Current.Report(new Report.Partial(2, "draft"));
        driver.Current.Text("finished");
        Assert.Equal(CarriedOut, (await rig.Call(Interrupt, id)).Reply?.Message.Kind);
        Assert.Single(driver.Starts);
        var record = rig.Record();
        Assert.DoesNotContain(record, Rig.Written(RunClosed, id).Invoke);
        var partial = Assert.Single(record, m => m.Message.Kind == Entered && SessionFact.Read(m.Message) is SessionFact.Entered { Entry.Kind: Entry.Partial });
        Assert.True(partial.Seq < record.First(Rig.Written(TurnEnded, id)).Seq);
        Assert.Equal(Scripted.Said, ((SessionFact.Entered)SessionFact.Read(partial.Message)).Entry.Text);
    }

    [Theory, ClassData(typeof(Both))]
    public async Task A_throwing_close_preserves_the_stop_or_park_and_releases_the_place(bool park)
    {
        var driver = new Scripted("held", breaks: Scripted.CloseThrows, handsBack: false);
        await using var rig = await Rig.Open(new Policy(Rig.Ending), driver, new Scripted(Rig.Provider));
        rig.Load.MemoryAvailable = 0;
        var (id, _) = await rig.Start("first", new Cast("held"), until: SessionState.WaitingOnPerson);
        var (next, _) = await rig.Start("next", until: SessionState.Queued);

        if (park)
        {
            await rig.Call(Interrupt, id);
            rig.Clock.Now = rig.Record().Single(Rig.Written(Park, id)).Message.Due!.Value;
        }
        else Assert.Equal(CarriedOut, (await rig.Call(Stop, id)).Reply?.Message.Kind);
        var read = await rig.Until(Rig.Became(next, SessionState.Done));
        Assert.Contains(read, Rig.Became(id, park ? SessionState.WaitingOnPerson : SessionState.Stopped).Invoke);
        Assert.Single(read, Rig.Written(RunClosed, id).Invoke);
        Assert.DoesNotContain(read, Rig.Written(Closed, id).Invoke);
    }

    [Fact]
    public async Task A_say_whose_call_throws_is_answered_and_its_session_stops_with_the_reason()
    {
        var driver = new Scripted(Rig.Provider, new TaskCompletionSource().Task, Scripted.SayThrows, handsBack: false, midTurn: true);
        await using var rig = await Rig.Open(drivers: driver);
        var (id, _) = await rig.Start("build it");
        await rig.Until(Rig.Written(TurnStarted, id));

        var answer = await rig.Call(Say, id, "and test it");

        Assert.NotNull(answer.Reply);
        Assert.Contains(Scripted.Fell, Rig.Body((await rig.Until(Rig.Became(id, SessionState.Stopped)))[^1])["why"]!.GetValue<string>());

        // The cut turn goes on. The words may have been heard, so nobody says them a second time.
        driver.BeforeTurn = null;
        var resumed = await rig.Call(Resume, id);
        await rig.Until(m => Rig.Written(TurnEnded, id)(m) && Rig.Body(m)["turn"]!.GetValue<int>() == 2, resumed.Seq);
        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson), resumed.Seq);
        Assert.Equal([Entry.Brief, Entry.Continue], driver.Turns.Select(t => t.Input.Kind));
    }

    [Fact]
    public async Task A_verb_held_while_it_is_carried_out_holds_up_no_other_sessions_request()
    {
        var hold = new TaskCompletionSource();
        await using var rig = await Rig.Open(null, deaf, new Scripted("other", hold.Task));
        var (first, _) = await rig.Start("first");
        await rig.Until(Rig.Written(TurnStarted, first));
        var (second, _) = await rig.Start("second", new Cast("other"));
        await rig.Until(Rig.Written(TurnStarted, second));
        var interrupting = rig.Call(Interrupt, first);
        await deaf.Interrupted.WaitAsync(Patience.Token);

        hold.SetResult();

        await rig.Until(Rig.Written(Closed, second));
        Assert.False(interrupting.IsCompleted);
    }

    [Fact]
    public async Task A_resume_opens_the_next_attempt_from_the_entries_kept_waits_on_the_person_and_ignores_the_previous_run()
    {
        var driver = new Scripted(Rig.Provider, handsBack: false);
        await using var rig = await Rig.Open(drivers: driver);
        var (id, _) = await rig.Start("build it", until: SessionState.WaitingOnPerson);
        await rig.Call(Stop, id);
        var old = driver.Current;
        old.Report(new Report.ActProposed(new(1, 1, "late"), ActClass.Run, null, "old"));

        var answer = await rig.Call(Resume, id);

        Assert.Equal(CarriedOut, answer.Reply?.Message.Kind);
        var read = await rig.Until(m => Rig.Became(id, SessionState.WaitingOnPerson)(m) && m.Seq > answer.Reply!.Seq);
        Assert.Equal([Value.Of(1), Value.Of(2)], rig.Record().Where(m => m.Message.Kind == ConfigurationService.Prepare).Select(m => m.Message.Attrs["attempt"]));
        Assert.Equal(2, Rig.Body(read.Last(Rig.Written(Opened, id)))["attempt"]!.GetValue<int>());
        Assert.Equal(read.Where(Rig.Written(Entered, id)).Select(m => Rig.Body(m)["entry"]!["n"]!.GetValue<int>()), driver.Starts.Last().Window.Select(e => e.N));
        Assert.Single(read, Rig.Written(TurnStarted, id).Invoke);
        Assert.DoesNotContain(read, Rig.Written(ActIntent, id).Invoke);

        old.Report(new Report.TurnEnded(1, "late"));
        await rig.Call(Say, id, "go on");
        var next = await rig.Until(m => Rig.Written(TurnStarted, id)(m) && m.Seq > answer.Reply!.Seq);
        Assert.DoesNotContain(next, m => Rig.Written(TurnEnded, id)(m) && Rig.Body(m)["reason"]!.GetValue<string>() == "late");
    }

    [Theory, ClassData(typeof(Both))]
    public async Task Equal_holders_keep_arrival_order_even_when_a_stopped_session_queues_again_on_resume(bool resume)
    {
        var hold = new TaskCompletionSource();
        await using var rig = await Rig.Open(new Policy(Rig.Ending), new Scripted("held", hold.Task), new Scripted(Rig.Provider));
        rig.Load.MemoryAvailable = 0;
        var (first, _) = await rig.Start("first", new Cast("held"));
        await rig.Until(Rig.Written(TurnStarted, first));
        var (second, _) = await rig.Start("second", until: SessionState.Queued);
        if (resume)
        {
            await rig.Call(Stop, second);
            var resumed = await rig.Call(Resume, second);
            await rig.Until(m => Rig.Became(second, SessionState.Queued)(m) && m.Seq > resumed.Reply!.Seq);
        }
        var (third, _) = await rig.Start("third", until: SessionState.Queued);
        hold.SetResult();

        await rig.Until(Rig.Became(second, SessionState.Done));
        await rig.Until(Rig.Written(RunClosed, third));
        var record = rig.Record();
        Assert.Equal(resume ? [Value.Of(1), Value.Of(2)] : new[] { Value.Of(1) },
            record.Where(m => m.Message.Kind == ConfigurationService.Prepare && m.Message.Subject == second).Select(m => m.Message.Attrs["attempt"]));
        Assert.Equal([(first, RunOpened), (first, RunClosed), (second, RunOpened), (second, RunClosed), (third, RunOpened), (third, RunClosed)],
            record.Where(m => m.Message.Kind is RunOpened or RunClosed).Select(m => (m.Message.Subject, m.Message.Kind)));
    }

    [Theory]
    [InlineData("its session's life", Interrupt, "no turn of it is running")]
    [InlineData("no life", Context, "it names no session")]
    public async Task An_invalid_request_is_refused_with_the_sentence_why_even_after_backoff(string route, string kind, string why)
    {
        await using var rig = await Rig.Open(drivers: new Scripted(Rig.Provider, handsBack: false));
        var (id, _) = await rig.Start("build it", until: SessionState.WaitingOnPerson);

        rig.Store.FailOnce(Refused, new Rig.Recorded.Busy());
        var pending = rig.Call(kind, route == "no life" ? "nobody" : id);
        await rig.Advance(rig.Backoff, Task.WhenAny(pending, rig.RuntimeEnded));
        var answer = await pending;

        Assert.Equal(Refused, answer.Reply?.Message.Kind);
        Assert.Contains(why, answer.Reply!.Message.Text);
    }
}
