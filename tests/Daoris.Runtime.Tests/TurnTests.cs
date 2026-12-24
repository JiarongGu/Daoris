using System.Text.Json;
using System.Text.Json.Nodes;
using Daoris.Runtime.Protocol;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Runtime.Tests;

public sealed class TurnTests
{
    readonly Scripted driver = WaitFixture.Held();

    [Fact]
    public async Task Shutdown_cancels_an_attachment_before_the_first_run()
    {
        await using var rig = await Rig.Open(drivers: driver);
        var attached = new TaskCompletionSource<CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.Attached = opening =>
        {
            attached.SetResult(opening.Until);
            return release.Task.WaitAsync(opening.Until);
        };
        await rig.Start("build");
        try
        {
            var until = await attached.Task.WaitAsync(Patience.Token);
            rig.RequestStop();
            Assert.True(until.IsCancellationRequested);
            await rig.RuntimeEnded.WaitAsync(TimeSpan.FromSeconds(10));
        }
        finally { release.TrySetResult(); }
        Assert.Empty(driver.Starts);
    }

    [Fact]
    public async Task A_late_proposal_of_the_same_run_is_cut_even_after_another_turn_starts()
    {
        await using var rig = await Rig.Open(drivers: driver);
        var id = await rig.Running();
        var sink = driver.Current;
        await rig.Yield(id, sink);
        var late = new Report.ActProposed(new(1, 1, "late"), ActClass.Other, null, "inspect");
        sink.Report(late);
        var second = await rig.SayAndRun(id, "again", 2);
        var later = late with { Act = new(1, 1, "later") };
        sink.Report(later);
        sink.Report(late with { Act = new(2, 2, "wrong run") });
        sink.End("yielded");

        var read = await rig.Until(m => m.Seq > second.Seq && m.Message.Kind is Closed or TurnEnded);
        foreach (var kind in new[] { ActIntent, ActCutOff })
            Assert.Equal([late.Act, later.Act], read.Where(Rig.Written(kind, id)).Select(m => Rig.Body(m)["act"].Deserialize<ActId>(JsonSerializerOptions.Web)));
        Assert.Equal("yielded", Rig.Body(read[^1])["reason"]!.ToString());
    }

    [Fact]
    public async Task ActDone_for_another_turn_breaks_the_card_even_when_the_id_matches()
    {
        await using var rig = await Rig.Open(drivers: driver);
        var id = await rig.Running();
        var sink = driver.Current;
        await rig.Call(Say, id, "again");
        sink.End("yielded");
        var second = await rig.Ran(id, 2);
        sink.Report(new Report.ActProposed(new(1, 2, "a"), ActClass.Other, null, "inspect"));
        sink.Report(new Report.ActDone(new(1, 1, "a"), "old"));
        sink.End("yielded");

        var read = await rig.Until(m => m.Seq > second.Seq && (Rig.Written(Closed, id)(m) || Rig.Became(id, SessionState.WaitingOnPerson)(m)));
        Assert.Contains("ActDone", Rig.Body(Assert.Single(read, Rig.Written(Closed, id).Invoke))["failed"]!.ToString());
    }

    [Fact]
    public async Task A_context_breakdown_can_follow_the_answer_without_becoming_another_turn()
    {
        await using var rig = await Rig.Open(drivers: driver);
        var id = await rig.Running();
        var sink = driver.Current;
        sink.Fill(140, 32_000);
        await rig.Yield(id, sink, "ready");
        var details = new Report.Fill(1, 149, 32_000, driver.Ran.Model!)
        {
            Categories = [new("Messages", 149), new("Tools", 90, "tools", true)]
        };
        sink.Report(details);
        sink.Report(details with { Model = "another", Tokens = 999 });
        await rig.SayAndRun(id, "again", 2);
        var read = rig.Record();
        Assert.Equal(2, read.Count(Rig.Written(Filled, id).Invoke));
        Assert.Single(read, Rig.Written(TurnEnded, id).Invoke);
        var live = Rig.Body((await rig.Call(Context, id)).Reply!)["live"]!;
        Assert.Equal(149, live["tokens"]!.GetValue<int>());
        Assert.True(live["categories"]![1]!["deferred"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Late_reports_cannot_finish_or_add_text_or_usage_to_the_next_turn()
    {
        await using var rig = await Rig.Open(drivers: driver);
        var id = await rig.Running();
        var sink = driver.Current;
        await rig.Call(Say, id, "again");
        var first = new Report.TurnEnded(1, "interrupted");
        sink.Report(first);
        var second = await rig.Ran(id, 2);

        sink.Report(first);
        sink.Report(driver.Ran with { Turn = 1, Model = "old" });
        sink.Report(new Report.Partial(1, "old"));
        sink.Report(new Report.Text(1, "old"));
        sink.Report(new Report.Thought(1, "old"));
        sink.Report(new Report.Usage(1, 10, 5));
        sink.Report(new Report.Fill(1, 20, 100, "old"));
        sink.Report(new Report.Fill(1, 20, 100, driver.Ran.Model!) { Categories = [new("Messages", 20)] });
        sink.End("yielded");

        var read = await rig.Until(Rig.Written(TurnEnded, id), second.Seq);
        Assert.Equal("yielded", Rig.Body(read[^1])["reason"]!.GetValue<string>());
        Assert.DoesNotContain(read, m => m.Seq > second.Seq && m.Message.Kind is TurnRan or Streamed or Entered or Used or Filled);
    }

    [Fact]
    public async Task A_pending_usage_commit_does_not_delay_another_sessions_submission()
    {
        await using var rig = await Rig.Open(drivers: [WaitFixture.Held(), WaitFixture.Held("second")]);
        var (first, _) = await rig.Start("build");
        var (second, _) = await rig.Start("review", new("second"));
        await rig.Ran(first, 1);
        await rig.Ran(second, 1);
        Task<bool> Usage(string id) => rig.Service.WriteAsync(new([new SessionFact.Used(id, 1, 1, new(1, 1, 2))], []));
        Task<bool>? other = null;
        Task<Sent>? marker = null;
        rig.Store.Writing = changes =>
        {
            if (!changes.Messages.Any(Rig.Written(Used, first))) return;
            // Queue both while the first commit is still pending, before the kernel can finish it.
            other = Usage(second);
            marker = rig.Window.SendAdmittedAsync(new Message("marker", second));
        };
        await Usage(first).WaitAsync(Patience.Token);
        Assert.NotNull(other);
        Assert.NotNull(marker);
        await other.WaitAsync(Patience.Token);
        var sent = await marker.WaitAsync(Patience.Token);
        Assert.True(rig.Record().Single(Rig.Written(Used, second)).Seq < sent.Seq);
    }

    const string Restricted = "a restricted session on a driver that cannot restrict";

    [Fact]
    public async Task A_start_override_gives_the_consumer_and_driver_the_same_provider_and_selected_account()
    {
        var settings = JsonNode.Parse(Rig.Machine())!;
        settings["defaults"]!["cast"]!["provider"] = "other";
        settings["accounts"] = JsonNode.Parse(Rig.Accounts);
        var driver = new Scripted(Rig.Provider, handsBack: false);
        await using var rig = await Rig.Open(settings.ToJsonString(), drivers: driver);
        var start = rig.Starting("build", new Cast(Rig.Provider, "asked"));
        var attrs = start.Attrs.With("effort", "low").With("account", "spare");
        var answer = await rig.Window.CallAsync(start with { Attrs = attrs }).WaitAsync(Patience.Token);
        var id = answer.Reply!.Message.Subject;
        await rig.Ran(id, 1);

        var consumer = Assert.Single(rig.Store.Load().Consumers, c => c.Attrs["session"] == Value.Of(id));
        Assert.Equal((Value.Of(Rig.Provider), Value.Of("spare")), (consumer.Attrs["provider"], consumer.Attrs["account"]));
        var run = Assert.Single(driver.Starts);
        Assert.Equal(new Cast(Rig.Provider, "asked", "low", "spare"), run.Cast);
        Assert.Equal("/spare", run.Env["WORK_HOME"]);
        var record = rig.Record();
        Assert.Equal("spare", Rig.Body(record.Single(Rig.Written(Requested, id)))["asked"]!["account"]!.GetValue<string>());
        Assert.Equal("spare", Rig.Body(record.Single(Rig.Written(RunOpened, id)))["cast"]!["account"]!.GetValue<string>());
        Assert.Equal(Value.List(), record.Single(m => m.Message.Kind == ConfigurationService.Prepare).Message.Attrs["except"]);
    }

    [Fact]
    public async Task A_provider_failure_keeps_the_run_and_ends_only_its_turn_with_the_latest_evidence()
    {
        var driver = new Scripted(Rig.Provider, new TaskCompletionSource().Task);
        await using var rig = await Rig.Open(drivers: driver);
        var id = await rig.Running();
        var actual = driver.Ran with { Model = "another" };
        var sink = driver.Current;
        sink.Report(actual with { Turn = 1, Effort = null });
        sink.Thought("plan", 6);
        sink.Report(new Report.Usage(1, 12, 1));
        sink.Report(new Report.Usage(1, 20, 4));
        sink.Fill(17, 100_000, actual.Model);
        sink.Report(Report.TurnEnded.ProviderFailure(1, "busy"));

        var read = await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));
        var end = Rig.Body(read.Single(Rig.Written(TurnEnded, id)));
        Assert.Equal(("providerFailed", "busy"), (end["reason"]!.GetValue<string>(), end["detail"]!.GetValue<string>()));
        // A report names what runs as a whole. An effort the provider leaves out is not one it named before.
        Assert.Equal(actual with { Effort = null }, end["ran"].Deserialize<Report.Ran>(JsonSerializerOptions.Web));
        Assert.Equal(new Report.Usage(0, 20, 4), Rig.Body(read.Last(Rig.Written(Used, id)))["usage"].Deserialize<Report.Usage>(JsonSerializerOptions.Web));
        Assert.Null(end["usage"]);
        var view = Rig.Body((await rig.Call(Context, id)).Reply!);
        Assert.Equal(new Report.Fill(0, 17, 100_000, actual.Model), view["live"].Deserialize<Report.Fill>(JsonSerializerOptions.Web));
        var thought = view["entries"]!.AsArray().Last()!;
        Assert.Equal(("agent", "thought", 6), (thought["author"]!.GetValue<string>(), thought["source"]!.GetValue<string>(), thought["size"]!.GetValue<int>()));

        await rig.SayAndRun(id, "again", 2);
        Assert.Empty(rig.Service.Accounts);
        Assert.Single(driver.Starts);
    }

    [Fact]
    public async Task Provider_events_survive_replay_and_a_cut_keeps_the_usage_and_exit_evidence()
    {
        var driver = new Scripted(Rig.Provider, new TaskCompletionSource().Task);
        await using var rig = await Rig.Open(new Policy(Rig.Ending, Retries: 0), driver);
        var id = await rig.Running();
        var sink = driver.Current;
        sink.Report(new Report.Malformed("{?"));
        sink.Report(new Report.ProviderCompacted());
        sink.Report(new Report.LimitHit(Resets: rig.Clock.Now));
        sink.Report(new Report.Usage(1, 30, 9));
        await rig.Until(Rig.Written(Used, id));
        Assert.Null(rig.Service.Accounts.GetValueOrDefault(new(Rig.Provider, null))?.LimitedUntil);
        sink.Report(new Report.RunEnded("died", 12, ["last"]));
        await rig.Until(Rig.Became(id, SessionState.Failed));

        await using var again = await rig.Restart(driver);
        var record = again.Record();
        JsonElement Fact(string kind) => JsonSerializer.Deserialize<JsonElement>(record.Single(Rig.Written(kind, id)).Message.Body);
        Assert.Equal("{?", Fact("run.malformed@1").GetProperty("raw").GetString());
        Assert.Equal(1, Fact("context.compacted@1").GetProperty("run").GetInt32());
        Assert.Equal(rig.Clock.Now, Fact("account.limited@1").GetProperty("resets").GetDateTimeOffset());
        Assert.Equal(9, Fact(Used).GetProperty("usage").GetProperty("output").GetInt32());
        Assert.Empty(again.Service.Accounts);
        var closed = Fact(RunClosed);
        Assert.Equal((12, "last"), (closed.GetProperty("exit").GetInt32(), closed.GetProperty("lastLines")[0].GetString()));
    }

    [Fact]
    public async Task A_start_sent_at_the_first_replay_survives_a_crash_at_its_answer_before_prepare()
    {
        var cast = new Cast(Rig.Provider, "asked");
        Task<(string, Stored)>? start = null;
        await using var rig = await Rig.Open(new Rig.Recorded(), Rig.Machine(), null, [], r => r.Store.Wrote = m =>
        {
            if (Rig.Written(Kinds.GroupCreate, "runtime.facts")(m)) start = r.Start("build it", cast);
            if (m.Message.Kind == Started) _ = r.DropRuntime();
        });
        var (id, answer) = await start!;

        Assert.Equal(Started, answer.Message.Kind);
        Assert.True(rig.Record().Single(Rig.Written(Requested, id)).Seq < answer.Seq);
        var driver = new Scripted(Rig.Provider);
        await using var again = await rig.Restart(driver);

        await again.Until(Rig.Written(Closed, id));
        var prepare = Assert.Single(again.Record(), m => m.Message.Kind == ConfigurationService.Prepare);
        Assert.Equal((Value.Of(id), true), (prepare.Message.Attrs["session"], answer.Seq < prepare.Seq));
        Assert.Equal("build it", Assert.Single(driver.Turns).Input.Text);
        Assert.Equal(cast, Rig.Body(again.Record().Single(Rig.Written(Opened, id)))["asked"].Deserialize<Cast>(JsonSerializerOptions.Web));
    }

    [Theory]
    [InlineData(Requested)]
    [InlineData(null)]
    public async Task A_denied_or_folderless_start_refuses_the_request_and_keeps_serving(string? deny)
    {
        await using var rig = await Rig.Open(new Rig.Recorded { Deny = deny }, Rig.Machine(), null, []);
        var request = rig.Starting("build");
        // A conversation that names no folder gets its own. A task's checkout has to be named.
        if (deny is null) request = request with { Attrs = Attrs.None.With("role", "builder").With("lease", "checkout") };
        var start = await rig.Window.CallAsync(request).WaitAsync(Patience.Token);
        Assert.Equal(Refused, start.Reply?.Message.Kind);
        Assert.Equal(Refused, (await rig.Call(Context, start.Seq.ToString())).Reply?.Message.Kind);
    }

    [Fact]
    public async Task A_denied_turn_start_fails_the_session_without_committing_the_opening()
    {
        var driver = new Scripted(Rig.Provider);
        await using var rig = await Rig.Open(new Rig.Recorded { Deny = TurnStarted }, Rig.Machine(), null, [driver]);
        var (id, _) = await rig.Start("build");
        await driver.Disposed.Task.WaitAsync(Patience.Token);
        await rig.Until(Rig.Became(id, SessionState.Failed));
        Assert.Empty(Rig.Body((await rig.Call(Context, id)).Reply!)["runs"]!.AsArray());
        Assert.DoesNotContain(rig.Record(), Rig.Written(RunOpened, id).Invoke);
        Assert.Contains(rig.Record(), Rig.Became(id, SessionState.Failed).Invoke);
        Assert.Empty(driver.Turns);
    }

    [Theory, ClassData(typeof(Both))]
    public async Task A_late_or_stale_start_leaves_no_session(bool withdraw)
    {
        await using var rig = await Rig.Open();
        rig.Store.Taken = take =>
        {
            if (take.Taker != rig.Runtime || !take.Request) return;
            rig.Store.Taken = null;
            _ = withdraw ? rig.Window.SendAsync(new Message(Kinds.Withdraw, "kernel") { Body = $$"""{"seq":{{take.Seq}}}""" }) : rig.Return(take);
        };
        var lost = await rig.Window.SendAdmittedAsync(rig.Starting("build it", folder: "/work"));
        var (id, _) = await rig.Start("build it after all", folder: "/work");
        await rig.Until(Rig.Written(Opened, id));
        Assert.Equal(Refused, (await rig.Call(Context, lost.Seq.ToString())).Reply?.Message.Kind);
        Assert.Equal(id, Assert.Single(rig.Record(), m => m.Message.Kind == Requested).Message.Subject);
        Assert.Equal([Value.Of(id)], rig.Record().Where(m => m.Message.Kind == ConfigurationService.Prepare).Select(m => m.Message.Attrs["session"]));
    }

    [Theory]
    [InlineData("runtime.drain@1", "the runtime does not serve it yet")]
    [InlineData(Session.HandBack, "only a session the runtime holds hands back")]
    public async Task A_request_not_served_yet_and_a_hand_back_from_no_session_of_the_runtimes_are_refused_with_their_sentence(string asked, string why)
    {
        await using var rig = await Rig.Open();

        var answer = await rig.Call(asked == Session.HandBack ? HandBack : asked);

        Assert.Equal(Refused, answer.Reply?.Message.Kind);
        Assert.Contains(why, answer.Reply!.Message.Text);
    }

    [Theory]
    [InlineData("model-asked")]
    [InlineData(null)]
    public async Task A_turn_records_the_cast_asked_what_ran_and_the_act_with_its_intent_before_its_outcome(string? model)
    {
        var driver = new Scripted(Rig.Provider);
        await using var rig = await Rig.Open(drivers: driver);
        var asked = model is null ? null : new Cast(Rig.Provider, model);

        var (id, _) = await rig.Start("build it", asked);

        var record = await rig.Until(Rig.Written(Closed, id));
        Assert.Equal(Scripted.Parts, record.Where(Rig.Written(Streamed, id)).Select(m => Rig.Body(m)["text"]!.GetValue<string>()));
        var written = record.Where(m => m.From == rig.Runtime && m.Message.Kind is not (Became or Streamed)).ToList();
        Assert.Equal([Requested, Opened, Entered, Entered, RunOpened, TurnStarted, TurnRan, Entered, ActIntent, ActOutcome, TurnEnded, RunClosed, Closed],
            written.Select(m => m.Message.Kind));
        var entries = written.Where(m => m.Message.Kind == Entered).Select(m => Rig.Body(m)["entry"]!).ToList();
        Assert.Equal([(Entry.Instructions, 1), (Entry.Brief, 2), (Entry.Said, 3)], entries.Select(e => (e["kind"]!.GetValue<string>(), e["n"]!.GetValue<int>())));
        Assert.Equal(["build it", Scripted.Said], entries.Skip(1).Select(e => e["text"]!.GetValue<string>()));
        Assert.Equal(2, Rig.Body(written.Single(m => m.Message.Kind == TurnStarted))["input"]!.GetValue<int>());
        Assert.Equal(asked, Rig.Body(written.Single(m => m.Message.Kind == Opened))["asked"].Deserialize<Cast>(JsonSerializerOptions.Web));
        Assert.Equal(driver.Ran, Rig.Body(written.Single(m => m.Message.Kind == TurnEnded))["ran"].Deserialize<Report.Ran>(JsonSerializerOptions.Web));
        Assert.Equal(Scripted.Result, Rig.Body(written[^1])["result"]!.GetValue<string>());

        var opening = written.Single(Rig.Written(Opened, id));
        var consumer = Rig.Body(opening)["consumer"]!.GetValue<long>();
        var prepared = rig.Record().Single(Rig.Written(ConfigurationService.Prepared, id));
        Assert.Equal(prepared.Message.Re, opening.Message.Re);
        Assert.Equal(consumer, Given.FromBody(prepared.Message.Body).Consumer);
        var intent = written.Single(Rig.Written(ActIntent, id));
        var act = rig.Record().Single(Rig.Written(HandBack, id));
        var outcome = written.Single(Rig.Written(ActOutcome, id));
        Assert.Contains(act, rig.Store.Commits.Single(c => c.Messages.Contains(intent)).Messages);
        var decided = rig.Store.Commits.SelectMany(c => c.Decisions).DistinctBy(d => d.Seq).Where(d => d.Seq == intent.Seq || d.Seq == act.Seq || d.Seq == outcome.Seq).ToList();
        Assert.Equal([intent.Seq, act.Seq, outcome.Seq], decided.Select(d => d.Seq));
        Assert.Equal((consumer, "allowed"), (act.From, decided[1].Outcome));
        Assert.Equal(Scripted.Result, act.Message.Body);
        Assert.Equal((intent.Seq, act.Seq), (act.Message.Re, outcome.Message.Re));
    }

    [Theory, ClassData(typeof(Both))]
    public async Task A_hand_back_closes_the_session_before_release_even_when_it_lands_in_backoff(bool dies)
    {
        var driver = new Scripted(Rig.Provider);
        var settings = JsonNode.Parse(Rig.Machine())!;
        if (dies) settings["defaults"]!["doors"]![Session.HandBack] = "ask";
        await using var rig = await Rig.Open(settings.ToJsonString(), drivers: driver);
        var (id, _) = await rig.Start("build it");
        if (dies)
        {
            var held = await rig.Asked();
            driver.Current.Report(new Report.RunEnded(Scripted.Fell, 1));
            await rig.Until(Rig.Written(RunClosed, id));
            await rig.Answer(held, "once");
        }
        var outcome = await rig.Until(Rig.Written(ActOutcome, id));
        if (dies) Assert.Contains("it is done", (await rig.Call(Stop, id)).Reply!.Message.Text);
        var consumer = Rig.Body(outcome.Single(Rig.Written(Opened, id)))["consumer"]!.GetValue<long>();

        var read = await rig.Until(m => m.Message.Kind == Kinds.ConsumerEnded && m.Message.Attrs["consumer"] == Value.Of(consumer));

        var release = Assert.Single(rig.Record(), m => m.Message.Kind == ConfigurationService.Release);
        Assert.Equal(Scripted.Result, Rig.Body(read.Single(Rig.Written(Closed, id)))["result"]!.GetValue<string>());
        Assert.Equal((Value.Of(id), Value.Of(1)), (release.Message.Attrs["session"], release.Message.Attrs["attempt"]));
        var closed = read.Single(Rig.Written(RunClosed, id)).Seq;
        Assert.Equal(dies, closed < outcome[^1].Seq);
        Assert.True(closed < release.Seq && release.Seq < read[^1].Seq);
    }

    [Theory]
    [InlineData("a cast with no provider", Opened + " " + Entered + " " + Entered + " " + Closed, "names no provider")]
    [InlineData("an unknown driver", Opened + " " + Entered + " " + Entered + " " + Closed, "nobody has no driver here")]
    [InlineData("unknown model", Opened + " " + Entered + " " + Entered + " " + Closed, "missing is not a model its driver offers")]
    [InlineData("a refused prepare", Closed, "its place names both a repository and a room")]
    [InlineData(Scripted.NotReady, Opened + " " + Entered + " " + Entered + " " + RunClosed + " " + Closed, "its run's first report was not Ready")]
    [InlineData(Scripted.OpenThrows, Opened + " " + Entered + " " + Entered + " " + RunClosed + " " + Closed, "died")]
    [InlineData(Scripted.Throws, Opened + " " + Entered + " " + Entered + " " + RunOpened + " " + TurnStarted + " " + TurnEnded + " " + RunClosed + " " + Closed, Scripted.Fell)]
    [InlineData(Restricted, Opened + " " + Entered + " " + Entered + " " + Closed, "cannot be kept from using its other tools")]
    public async Task A_session_that_fails_ends_with_its_reason_and_once_prepared_is_released(string failure, string written, string why)
    {
        await using var rig = await Rig.Open(Rig.Machine(restricted: failure == Restricted), drivers: new Scripted(Rig.Provider, breaks: failure,
            restrictable: failure != Restricted));

        var (id, _) = await rig.Start("build it", failure switch
        {
            "a cast with no provider" => new Cast(Model: "m"),
            "an unknown driver" => new Cast("nobody"),
            "unknown model" => new Cast(Rig.Provider, "missing"),
            _ => null,
        }, both: failure == "a refused prepare");

        var facts = (await rig.Until(Rig.Written(Closed, id))).Where(m => m.From == rig.Runtime && m.Message.Subject == id && m.Message.Kind is not (Became or Requested)).ToList();
        Assert.Equal(written.Split(' '), facts.Select(m => m.Message.Kind));
        Assert.Contains(why, Rig.Body(facts[^1])["failed"]?.GetValue<string>());
        if (failure == Scripted.OpenThrows) Assert.Equal(12, Rig.Body(facts[^2])["exit"]!.GetValue<int>());
        if (facts[0].Message.Kind == Opened)
            await rig.Until(m => m.Message.Kind == Kinds.ConsumerEnded && m.Message.Attrs["consumer"] == Value.Of(Rig.Body(facts[0])["consumer"]!.GetValue<long>()));
    }

    [Fact]
    public async Task An_expired_offer_stays_out_of_the_queue_and_a_late_receipt_completes_its_turn()
    {
        var offered = new TaskCompletionSource<Entry>(TaskCreationOptions.RunContinuationsAsynchronously);
        var driver = new Scripted(Rig.Provider, new TaskCompletionSource().Task, midTurn: true) { Offering = offered.SetResult };
        await using var rig = await Rig.Open(drivers: driver);
        var id = await rig.Running();
        await rig.Call(Say, id, "extra");
        var entry = await offered.Task.WaitAsync(Patience.Token);
        await rig.Yield(id, driver.Current, "reply");
        rig.Clock.Now += Rig.Ending;
        await rig.Until(Rig.Written(Unconfirmed, id));
        async Task<JsonNode> Window() => Rig.Body((await rig.Call(Context, id)).Reply!);
        var before = await Window();
        Assert.Empty(before["waiting"]!.AsArray());
        Assert.DoesNotContain(before["entries"]!.AsArray(), e => e!["n"]!.GetValue<int>() == entry.N);
        driver.Current.Report(new Report.SayNotTaken(entry.N));
        driver.Current.Report(new Report.SayTaken(entry.N));
        driver.Current.Report(new Report.SayTaken(entry.N));
        driver.Current.Report(new Report.Malformed("barrier"));
        var read = await rig.Until(m => m.Message.Kind is Malformed or Closed);
        Assert.Single(read, Rig.Written(Taken, id).Invoke);
        Assert.Equal(["extra", "reply"], (await Window())["entries"]!.AsArray().TakeLast(2).Select(e => e!["text"]!.GetValue<string>()));
    }

    [Fact]
    public async Task A_miss_without_an_offer_fails_the_session()
    {
        await using var rig = await Rig.Open(drivers: driver);
        var id = await rig.Running();
        driver.Current.Report(new Report.SayNotTaken(3));
        Assert.Contains("no offer pending", Rig.Body((await rig.Until(Rig.Written(Closed, id)))[^1])["failed"]?.ToString());
    }

    [Fact]
    public async Task Shutdown_cancels_a_stalled_turn_without_writing_any_session_fact()
    {
        var driver = new Scripted(Rig.Provider, new TaskCompletionSource().Task);
        await using var rig = await Rig.Open(drivers: driver);
        var id = await rig.Running("build it");
        var before = rig.Store.Load().LastSeq;
        await rig.Stop();
        Assert.True(Assert.Single(driver.Turns).Token.IsCancellationRequested);
        Assert.DoesNotContain(rig.Record(), m => m.Seq > before && SessionFact.Watched.Contains(m.Message.Kind));
    }
}
