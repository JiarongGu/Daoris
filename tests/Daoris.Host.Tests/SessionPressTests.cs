using System.Text;
using System.Text.Json;
using Daoris.Hal;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Daoris.Testing;
using Xunit;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Host.Tests;

/// <summary>What a person presses on a session, and the files and words that come back.</summary>
public sealed class SessionPressTests : HostFixture
{
    [Fact]
    public async Task The_first_ask_opens_the_cost_lease_and_the_window_follows_the_wait_to_its_grant()
    {
        load.MemoryAvailable = 0;
        var window = await Interactive();
        while (writes.Reader.TryRead(out var row))
            if (row.Message.Kind == "lease.open@1") Assert.NotEqual($"{home.Path.Text}/admission", row.Message.Subject);
        var first = await StartSession(window);
        Assert.EndsWith("/admission", (await Written("lease.open@1")).Message.Subject);
        await Written(TurnRan);
        var second = await StartSession(window, "/other");
        Task<Views.Words> Detail(string key) => Observe(window, rows =>
            rows.SingleOrDefault(r => r.Id == $"session/{second}" && r.Detail?.Key == key)?.Detail);
        Assert.Equal(first, (await Detail("views.room.memory")).Args!["behind"]);
        load.MemoryAvailable = load.MemoryTotal;
        await clock.UntilWaiting(clock.Now + Admission.Scheduler.Beat, bound.Token);
        clock.Now += Admission.Scheduler.Beat;
        await Detail("views.state.Working");
    }

    [Fact]
    public async Task A_retained_result_survives_replay_but_an_older_same_size_replacement_is_refused()
    {
        var whole = new string('x', Policy.WholeResult + 1);
        // Keep the filesystem clock behind the committed fact, even after SQLite truncation.
        clock.Now += TimeSpan.FromSeconds(1);
        var window = await Interactive(new("scripted", acts: [ActClass.Run], output: whole));
        var row = "session/" + await StartSession(window);
        var outcome = await Written(ActOutcome);
        var kept = JsonElement.Parse(outcome.Message.Body).GetProperty("result").GetProperty("kept").GetString()!;
        await Quit();
        window = await Open();
        window.Open(new(row));
        Task<Views.PressReply> Read() => Press(window, row, "inspect", new { mode = "artifact", path = outcome.Seq.ToString() });
        Assert.Equal(whole, (await Read()).Page?.Text);
        await files.WriteWholeAsync(home.Path / kept, Encoding.UTF8.GetBytes(whole[..^1] + "y"));
        Assert.Equal("inspect.changed", (await Read()).Refusal?.Words.Key);
        fileClock.Now = clock.Now.AddTicks(1);
        await files.WriteWholeAsync(home.Path / kept, Encoding.UTF8.GetBytes(whole));
        Assert.Equal(whole, (await Read()).Page?.Text);
    }

    [Fact]
    public async Task File_evidence_uses_the_system_that_ran_the_turn_before_the_record_is_read()
    {
        home = Home.Resolve(new MemoryPlatform(files, programs) { Load = load }, home.Path.Text);
        var (window, _, row) = await InteractiveSession();
        window.Open(new(row));
        var id = new ActId(1, 1, "observed");
        driver.Current.Report(new Report.ActProposed(id, ActClass.Read, null, "list")
            { Files = [new(@"/work/draft\notes", 3), new("/WORK/other"), new("./todo")] });
        driver.Current.Report(new Report.ActDone(id, "saved"));
        var intent = Assert.IsType<SessionFact.ActIntended>(SessionFact.Read((await Written(ActIntent)).Message));
        Assert.Equal([@"draft\notes", "/WORK/other", "todo"], intent.Files!.Select(f => f.Path));
        // The inspector reads the window's fold. A committed outcome can still be ahead of that watch.
        await Observe(window, rows => rows.SingleOrDefault(r => r.Evidence.IntentSeq is not null && r.Ended is not null), row);
        var index = (await Press(window, row, "inspect", new { mode = "index", path = "" })).Index!;
        var output = Assert.Single(index.Artifacts, o => o.Path == @"draft\notes" && o.Line == 3);
        await files.WriteWholeAsync(FilePath.Parse("/work") / output.Path!, "draft"u8.ToArray());
        var preview = await Press(window, row, "inspect", new { mode = "preview", path = output.Path });
        Assert.Equal("draft", preview.Page?.Text);
    }

    [Fact]
    public async Task Inspection_reads_only_the_open_session_and_rejects_a_replaced_folder()
    {
        var window = await Interactive();
        var root = FilePath.Parse("/work/session");
        await files.CreateFolderAsync(root);
        var row = $"session/{await StartSession(window, root.Text)}";
        await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row));
        window.Open(new(row));
        var request = new { mode = "preview", path = "readme.md", folder = "/work/ignored" };
        await files.WriteWholeAsync(root / "readme.md", "# 枝"u8.ToArray());
        var page = await Press(window, row, "inspect", request);
        Assert.Null(page.Refusal);
        Assert.Equal("# 枝", page.Page!.Text);
        var history = await Press(window, row, "inspect", new { mode = "committed", path = "" });
        Assert.Equal("inspect.noReservation", history.Refusal?.Words.Key);
        await files.MoveAsync(root, FilePath.Parse("/work/old"));
        await files.CreateFolderAsync(root);
        await files.WriteWholeAsync(root / "readme.md", "unrelated"u8.ToArray());
        Assert.Equal("inspect.changed", (await Press(window, row, "inspect", request)).Refusal?.Words.Key);
    }

    [Fact]
    public async Task A_busy_folder_names_the_session_in_the_windows_words()
    {
        var window = await Interactive();
        var id = await StartSession(window);
        var folder = "/WORK";
        var reply = await Press(window, "home", "start", new { role = "builder", folder, text = "more" });
        Assert.Equal("views.folderHeld", reply.Refusal?.Words.Key);
        Assert.Equal(id, reply.Refusal!.Words.Args!["session"]);
        Assert.Null(reply.Refusal.Text);
    }

    [Fact]
    public async Task A_direct_start_and_a_picked_folder_share_the_same_checkout()
    {
        var window = await Interactive();
        var picked = (await Press(window, "home", "folder")).Folder!;
        var folder = Path.Combine(picked, "chosen folder");
        var holder = await StartSession(window, $"{picked}/chosen folder");
        var reply = await Press(window, "home", "start", new { role = "builder", folder, text = "review" });
        Assert.Equal(holder, reply.Refusal?.Words.Args?["session"]);
    }

    [Fact]
    public async Task A_display_edit_replays_once_even_when_the_reply_was_lost_at_quit()
    {
        var (window, _, row) = await InteractiveSession();
        Assert.Null((await Press(window, row, "select")).Refusal);
        Assert.NotNull((await Press(window, row, "unpin")).Refusal);
        var original = await Press(window, row, "rename", new { text = "First" }, "rename");
        Assert.NotNull(original.Sequence);
        Assert.Null((await Press(window, row, "rename", new { text = "Second" })).Refusal);
        await Quit();
        var again = await Open();
        Assert.Equal(original.Sequence, (await Press(again, row, "rename", new { text = "First" }, "rename")).Sequence);
        var restored = again.Open(new("workspace")).Snapshot!;
        Assert.Equal(row, restored.Place);
        Assert.Equal("Second", restored.Rows.Single(r => r.Id == row).Text);
        Assert.NotNull((await Press(again, row, "seen", version: long.MaxValue)).Refusal);
    }

    [Fact]
    public async Task Start_and_send_rejoin_their_original_replies_after_quit()
    {
        var window = await Interactive();
        var folder = (await Press(window, "home", "folder")).Folder;
        var cancel = window.PressAsync(new("home", 1, "folder", null, "cancel"), () => Task.FromResult<string?>(null));
        Assert.Equal(new Views.PressReply(), await cancel.WaitAsync(bound.Token));
        var draft = new { role = "builder", folder, text = "build", workspace = "garden" };
        var preview = (await Press(window, "home", "preview", draft)).Preview!;
        Assert.Contains("cast.provider", preview.Origins.Keys);
        var start = await Press(window, "home", "start", draft, "start");
        var row = $"session/{start.Session}";
        await Written(TurnRan);
        Assert.Equal(("/work", preview.Cast.Provider), (driver.Starts.Single().Folder, driver.Describe().Provider));
        var send = await Press(window, row, "send", new { text = "queued" }, "send");
        Assert.Null(send.Refusal);
        await Quit();
        var again = await Open();
        Assert.Equal(start.Session, (await Press(again, "home", "start", draft, "start")).Session);
        Assert.Equal(send.Sequence, (await Press(again, row, "send", new { text = "queued" }, "send")).Sequence);
        var entry = Assert.Single(again.Open(new(row)).Snapshot!.Rows, r => r.Kind == "entry" && r.Text == "queued");
        Assert.Equal("send", entry.Evidence.Entry!.OperationId);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_limit_card_shows_the_recorded_reset_or_probe(bool probe)
    {
        var (window, _, row) = await InteractiveSession();
        driver.Current.Report(new Report.LimitHit(Resets: probe ? null : clock.Now.AddMinutes(1)));
        driver.Current.End("limited");
        var wait = Assert.IsType<SessionFact.Waiting>(SessionFact.Read((await Written(Waiting)).Message));
        await Written(Reset);
        var card = await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row)?.Limit);
        Assert.Equal((wait.Until, wait.Next, wait.Probe), (card.Until, card.Next, card.Probe));
    }
}
