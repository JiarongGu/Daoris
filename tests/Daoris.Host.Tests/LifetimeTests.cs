using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Daoris.Testing;
using Xunit;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Host.Tests;

/// <summary>A host opening, quitting, replaying and restarting over one home.</summary>
public sealed class LifetimeTests : HostFixture
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Two_spellings_are_one_instance_where_the_system_takes_them_for_one_home(bool folds)
    {
        var system = new MemoryPlatform(files, programs, new MemoryPaths(folds ? StringComparer.OrdinalIgnoreCase : null));
        string Instance(string? folder) => Home.Resolve(system, folder).Instance;
        Assert.Equal(Instance("/portable/state"), Instance(null));
        Assert.Equal(Instance("/desk/one"), Instance("/desk/one/"));
        Assert.Equal(folds, Instance("/desk/one") == Instance("/desk/ONE"));
        Assert.NotEqual(Instance("/desk/one"), Instance("/desk/two"));
    }

    [Fact]
    public async Task The_home_excludes_another_writer_even_between_stores()
    {
        using (await home.HoldAsync())
        {
            var refused = await Assert.ThrowsAsync<IOException>(() => Home.Resolve(home.Platform, home.Folder).HoldAsync());
            Assert.Contains($"pid {Environment.ProcessId}", refused.Message);
        }
        (await home.HoldAsync()).Dispose();
    }

    [Fact]
    public async Task Losing_the_service_reads_without_quitting_faults_the_host()
    {
        var window = await Open();
        // A lookup failure stops the kernel. Its ordinary reads end without throwing.
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            window.CallAsync(Request(Start, "work") with { Key = "lost" }).WaitAsync(bound.Token));
        var failure = await Assert.ThrowsAsync<InvalidOperationException>(() => running.WaitAsync(bound.Token));
        running = Task.CompletedTask;
        Assert.Contains("stopped", failure.Message);
        Assert.True(window.Closing.IsCancellationRequested);
    }

    [Fact]
    public async Task One_writer_quits_mid_turn_and_the_next_open_continues_it()
    {
        var window = await Open();
        await Assert.ThrowsAsync<IOException>(() => host.RunAsync(PressSeat.Desktop, _ => { }, faults.Add, quit.Token).WaitAsync(bound.Token));
        var id = await StartSession(window);
        await Written(TurnRan);
        Assert.Equal(1, programs.Alive);
        var context = await window.ContextAsync(new(id)).WaitAsync(bound.Token);
        Assert.Contains(context.Entries, entry => entry.Source == Runtime.Entry.Brief && entry.Text == "build");
        await Quit();
        Assert.Equal("the window is quitting", (await window.CallAsync(Request(Stop, id)).WaitAsync(bound.Token)).Reason);
        Assert.Equal("views.quitting", window.Open(new("home")).Refusal?.Words.Key);
        var again = await Open();
        Assert.Equal(id, (await Written(TurnRan)).Message.Subject);
        Assert.Equal(Runtime.Entry.Continue, driver.Turns.Last().Input.Kind);
        Assert.Contains(again.Open(new("home")).Snapshot!.Rows, r => r.Id == $"session/{id}");
    }

    [Fact]
    public async Task The_window_takes_a_waiting_ask_before_runtime_history_loads()
    {
        using (await home.HoldAsync())
        using (var store = new SqliteStore(Path.Combine(home.Folder, "record.db")))
        await using (var kernel = Microkernel.Open(store, clock, Wiring.Core.Charter, FakeClock.Retry, FakeClock.Lease))
        {
            var members = Wiring.Core.Attach(kernel);
            var config = members[Services.Config];
            await WindowAsks.OpenAsync(members[Services.Window], PressSeat.Desktop, policy.Backoff, clock).WaitAsync(bound.Token);
            var cardRequest = await Views.Tests.GateCard.Question(kernel, config, clock);
            recovering = (await config.SendAdmittedAsync(cardRequest with { Key = "waiting" }).WaitAsync(bound.Token)).Seq;
        }
        var stream = await Open();
        var card = await stream.Asks.ReadAsync(bound.Token);
        Assert.Equal(recovering, card.Message.Seq);
        Assert.False(early, "Runtime history began before the window took the ask");
    }

    [Fact]
    public async Task A_failed_first_open_surfaces_the_error_and_leaves_the_first_sequence_available()
    {
        var stream = await Open();
        Assert.Throws<ArgumentException>(() => stream.Open(new("session/missing")));
        Assert.Equal(1, stream.Open(new("home")).Snapshot!.Seq);
    }

    [Theory]
    [InlineData(false, "hal.folders")]
    [InlineData(false, WindowAsks.Group)]
    [InlineData(false, null)]
    [InlineData(true, null)]
    public async Task Quit_or_the_start_deadline_stops_the_open_in_progress(bool quitting, string? declaring)
    {
        committed = message =>
        {
            if (declaring is null ? message.Kind != ConfigurationService.Loaded :
                message.Kind != Kinds.GroupCreate || message.Subject != declaring) return;
            if (quitting) quit.Cancel(); else clock.Now += policy.Backoff;
        };
        var start = host.RunAsync(PressSeat.Desktop, _ => quit.Cancel(), faults.Add, quit.Token);
        if (quitting) await start.WaitAsync(bound.Token);
        else await Assert.ThrowsAnyAsync<TimeoutException>(() => start.WaitAsync(bound.Token));
        while (writes.Reader.TryRead(out var row))
            if (declaring is null || row.Message.Kind == Kinds.GroupJoin)
                Assert.NotEqual(declaring ?? WindowAsks.Group, row.Message.Subject);
    }

    [Fact]
    public async Task Quit_during_the_last_configuration_join_prevents_rule_registration()
    {
        committed = m => { if (m is { Kind: Kinds.GroupJoin, Subject: ConfigurationService.Asks }) quit.Cancel(); };
        await host.RunAsync(PressSeat.Desktop, _ => { }, faults.Add, quit.Token).WaitAsync(bound.Token);
        while (writes.Reader.TryRead(out var row)) Assert.NotEqual(Kinds.ConditionRegister, row.Message.Kind);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    public async Task A_committed_stop_is_answered_while_the_window_is_still_replaying(int leaseFactor)
    {
        // A registered repository costs a folder lease at every load, and this test counts the leases the stop recovery takes before the stop is claimed.
        await files.DeleteAsync(home.Path / Scope.Repository("lib").File(false));
        var window = await Open();
        var id = await StartSession(window);
        await Written(TurnRan);
        var part = new Message("note@1", id);
        await Task.WhenAll(Enumerable.Range(0, 1024).Select(_ => window.CallAsync(part))).WaitAsync(bound.Token);
        var stop = Request(Stop, id);
        var pending = window.CallAsync(stop);
        await driver.Interrupted.WaitAsync(bound.Token);
        await Quit();
        var original = await pending.WaitAsync(bound.Token);
        recovering = original.Seq;
        host = WithDriver(policy.Backoff * leaseFactor);
        var started = clock.Now;
        replay = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var opening = Open();
        await folding.Task.WaitAsync(bound.Token);
        Assert.False(early, "A folder lease or history began before the stop was claimed");
        Assert.True(clock.Now - started > policy.Backoff);
        var answer = await Written(CarriedOut);
        Assert.Equal(CarriedOut, recovered?.Reply?.Message.Kind);
        Assert.Equal(original.Seq, answer.Message.Re);
        Assert.False(opening.IsCompleted);
        replay.TrySetResult();
        var reopened = await opening;
        var retry = await reopened.CallAsync(stop).WaitAsync(bound.Token);
        Assert.Equal(answer.Seq, retry.Reply?.Seq);
        var rejoined = await Press(reopened, $"session/{id}", "stop", key: stop.Key);
        Assert.Equal((original.Seq, "views.done.stop"), (rejoined.Sequence, rejoined.Outcome?.Key));
    }

    [Fact]
    public async Task A_started_question_survives_quit_during_replay_and_again_with_its_permission_card_showing()
    {
        var (question, original) = await InterruptQuestion();
        var id = question.Subject;

        replay = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var opening = Open();
        await Written(ConfigurationService.Ask);
        quit.Cancel();
        await Written(Kinds.GroupLeave);
        replay.TrySetResult();
        await Quit();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => opening);
        Assert.False(windows.Reader.TryPeek(out _));
        var shown = await Open();
        var old = await shown.Asks.ReadAsync(bound.Token);
        await Written(ConfigurationService.Ask);
        await Quit();
        await old.Closed.WaitAsync(bound.Token);
        Assert.Equal("views.quitting", shown.Open(new("home")).Refusal?.Words.Key);
        Assert.Equal("views.quitting", (await Press(shown, $"ask/{old.Message.Seq}", "answer", new { answer = "once" }, version: old.Version)).Refusal?.Words.Key);
        folding = new(TaskCreationOptions.RunContinuationsAsynchronously);
        replay = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var arriving = Open(waitForReady: false);
        await Written(ConfigurationService.Ask);
        await folding.Task.WaitAsync(bound.Token);
        clock.Now += policy.Backoff / 4;
        var again = await arriving;
        Assert.False(again.Ready.IsCompleted);
        Assert.Equal("views.replaying", again.Open(new("home")).Refusal?.Words.Key);
        var card = await again.Asks.ReadAsync(bound.Token);
        var permission = Views.Permission.Live(card);
        Assert.Equal(["resume"], permission.Doors);
        Assert.Equal(card.Message.Message.Deadline, permission.Deadline);
        Assert.Equal(card.Version, permission.Version);
        Assert.NotEqual(old.Version, card.Version);
        Task<Views.PressReply> Allow(WindowAsk ask) =>
            Press(again, $"ask/{ask.Message.Seq}", "answer", new { answer = "once" }, version: ask.Version);
        Assert.Equal("views.stale", (await Allow(old)).Refusal?.Words.Key);
        var refused = await Press(again, $"ask/{card.Message.Seq}", "answer", new { answer = "missing" }, version: card.Version);
        Assert.Equal("the ask did not offer that answer", refused.Refusal?.Text);
        Assert.True(refused.Retryable);
        failAnswer = true;
        Assert.True(await Allow(card) is { Retryable: true, Refusal.Text: "busy" });
        Assert.Null((await Allow(card)).Refusal);
        await Written(TurnRan);
        replay.TrySetResult();
        driver.Current.Text("checked");
        driver.Current.End("yielded");
        var result = await again.CallAsync(question).WaitAsync(bound.Token);
        Assert.Equal((original.Seq, "checked"), (result.Seq, result.Reply?.Message.Body));
        await Quit();
        string? word;
        using (var record = new SqliteStore(Path.Combine(home.Folder, "record.db")))
            word = record.Ending(old.Message.Seq)!.Word;
        var reopened = await Open();
        var receipts = reopened.Open(new($"session/{id}")).Snapshot!.Rows.Select(r => r.Receipt).OfType<Views.PermissionReceipt>();
        Assert.Equal(word, receipts.Single(r => r.Card.Seq == old.Message.Seq).Word);
        var receipt = receipts.Single(r => r.Card.Seq == card.Message.Seq);
        Assert.Equal(("views.allowedOnce", id), (receipt.Outcome.Key, receipt.Card.Session));
        Assert.NotNull(receipt.Card.Input);
    }

    [Fact]
    public async Task Open_during_the_restart_notice_reports_the_drain_before_the_next_replay()
    {
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var draining = new TaskCompletionSource<Views.OpenReply>(TaskCreationOptions.RunContinuationsAsynchronously);
        WindowFeed feed = null!;
        feed = new(status =>
        {
            if (status.Ready) ready.TrySetResult();
            if (status is { Stream: 1, Restart: not null }) draining.TrySetResult(feed.Open(new("home")));
        }, _ => { });
        running = feed.RunAsync(host, PressSeat.Desktop, quit.Token);
        await ready.Task.WaitAsync(bound.Token);
        failures = 2;
        await StartSession(feed.Current!);
        var reply = await draining.Task.WaitAsync(bound.Token);
        Assert.False(reply.Status.Ready);
        Assert.Equal("views.restarting", reply.Refusal?.Words.Key);
    }

    [Fact]
    public async Task A_restart_discovered_during_the_quit_drain_still_explains_the_loss()
    {
        var window = await Open();
        quitOnLeave = true;
        failures = 2;
        var id = await StartSession(window);
        await running.WaitAsync(bound.Token);
        Assert.Contains(id, Assert.Single(faults).Message);
        Assert.Equal("views.restarting", window.Open(new("home")).Refusal?.Words.Key);
        Assert.False(windows.Reader.TryPeek(out _));
    }

    [Fact]
    public async Task Only_the_current_folder_press_keeps_a_choice_for_retry()
    {
        var picker = new FolderPicker();
        var picks = 0;
        Task<string?> Pick() => Task.FromResult<string?>((++picks).ToString());
        var first = await picker.Choose("a", Pick);
        Assert.Equal(first, await picker.Choose("a", Pick));
        Assert.NotEqual(first, await picker.Choose("b", Pick));
        Assert.NotEqual(first, await picker.Choose("a", Pick));
    }

    [Fact]
    public async Task A_restart_reports_the_loss_drains_Hal_and_accepts_the_pages_tail_on_a_new_stream()
    {
        var first = await Open();
        var picker = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var choose = new Views.PressRequest("home", 1, "folder", null, "choose");
        var picking = first.PressAsync(choose, () => picker.Task);
        var id = await StartSession(first);
        var consumer = Assert.IsType<SessionFact.Opened>(SessionFact.Read((await Written(Opened)).Message)).Consumer;
        await Written(TurnRan);
        await Observe(first, rows => rows.SingleOrDefault(r => r.Id == $"session/{id}"));
        var place = new Views.OpenRequest($"session/{id}", 1);
        var before = first.Open(place).Snapshot!;
        var waiting = first.CallAsync(Request(WorkAsk, id) with { About = consumer, Body = "check" });
        driver.Current.Report(new Report.ActProposed(new(1, 1, "write"), ActClass.Write, null, "edit") { NeedsDecision = true });
        var card = await first.Asks.ReadAsync(bound.Token);
        Assert.True(Views.Permission.Live(card).DeliversRefusalReason);
        var visible = before.Rows.Single(r => r.Id == place.Place).Navigation!.Position;
        Assert.Null((await Press(first, place.Place, "seen", version: visible)).Refusal);
        Assert.False(card.Closed.IsCompleted);
        Task<Views.PressReply>? press = null;
        using var listener = first.Closing.Register(() =>
            press = Press(first, $"ask/{card.Message.Seq}", "answer", new { answer = "once" }, version: card.Version));
        failures = 2;
        var lost = await StartSession(first, "/other");
        var next = await windows.Reader.ReadAsync(bound.Token);
        var fault = Assert.Single(faults);
        Assert.Contains(lost, fault.Message);
        Assert.IsAssignableFrom<TimeoutException>(fault.InnerException);
        Assert.True(first.Closing.IsCancellationRequested);
        Assert.Equal("the window is restarting", (await waiting.WaitAsync(bound.Token)).Reason);
        Assert.Equal("views.restarting", (await press!.WaitAsync(bound.Token)).Refusal?.Words.Key);
        Assert.Equal("views.restarting", first.Open(place).Refusal?.Words.Key);
        await next.Ready.WaitAsync(bound.Token);
        var initial = next.Open(place).Snapshot!;
        Assert.True((await picking.WaitAsync(bound.Token)).Retryable);
        Task<Views.PressReply> Retry() => next.PressAsync(choose, () => throw new Exception("second picker")).WaitAsync(bound.Token);
        var joined = Retry();
        choose = choose with { OperationId = "fresh" };
        var fresh = Retry();
        picker.SetResult("/work");
        Assert.Equal("/work", (await joined).Folder);
        Assert.Equal("/work", (await fresh).Folder);
        Assert.Equal("/work", (await Retry()).Folder);
        Assert.Equal((before.Place, 1L), (initial.Place, initial.Seq));
        Assert.Contains(initial.Rows, r => r.Kind == "earlier");
        await next.CallAsync(Request(Say, id) with { Body = "more" }).WaitAsync(bound.Token);
        await next.Changed.WaitAsync(bound.Token);
        Assert.Equal(initial.Seq + 1, next.Paint()?.Seq);
    }
}
