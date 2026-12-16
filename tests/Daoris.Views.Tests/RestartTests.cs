using System.Collections.Concurrent;
using System.Text.Json;
using Daoris.Configuration;
using Daoris.Runtime;
using Daoris.Runtime.Tests;
using Xunit;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Views.Tests;

public sealed class RestartTests
{
    static ReadHistory Follow(RecordWatch watch) => async window =>
    {
        var kinds = watch.Kinds.ToHashSet();
        void Observe(Kernel.Read read)
        {
            if (read.Group == "history" && kinds.Contains(read.Message.Message.Kind)) watch.Row(read);
        }
        watch.CaughtUp(await Rig.Replay(window, [.. Rig.History, .. kinds], Observe));
        return Observe;
    };

    [Fact]
    public async Task A_timed_out_offer_stays_unconfirmed_even_if_the_old_reply_arrives()
    {
        var store = new Rig.Recorded();
        var views = new ViewService(store.Broadcasts);
        var offered = new TaskCompletionSource<Entry>(TaskCreationOptions.RunContinuationsAsynchronously);
        var driver = new Scripted(Rig.Provider, new TaskCompletionSource().Task, midTurn: true) { Offering = offered.SetResult };
        await using var rig = await Rig.Open(store, Rig.Machine(), null, [driver], history: Follow(views.Watch));
        var id = await rig.Running();
        await rig.Call(Say, id, "extra");
        var entry = await offered.Task.WaitAsync(Patience.Token);
        rig.Clock.Now += Rig.Ending;
        await rig.Until(Rig.Written(Unconfirmed, id));
        driver.Current.Report(new Report.SayTaken(entry.N));
        driver.Current.End("yielded");
        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));
        var rows = views.Open(new($"session/{id}")).Rows;
        Assert.Empty(rows.Single(r => r.Kind == "session").Queue!);
        Assert.Equal("status.unconfirmed", rows.Single(r => r.Text == "extra").State?.Key);
    }

    [Fact]
    public async Task A_moved_helper_shows_the_hash_of_its_new_account_without_its_parents_queues()
    {
        var settings = $$"""
            { "version": 1, "accounts": {{Rig.Accounts}}, "queues": { "build": "work.build@1" },
              "doors": { "helper.start": { "kind": "act.helper.start@1", "is": "tool" } },
              "defaults": { "cast": { "provider": "scripted" }, "queues": { "build": true } } }
            """;
        var store = new Rig.Recorded();
        var views = new ViewService(store.Broadcasts);
        var driver = new Scripted(Rig.Provider, new TaskCompletionSource().Task);
        await using var rig = await Rig.Open(store, settings, null, [driver], history: Follow(views.Watch)).WaitAsync(Patience.Token);
        const string folder = "/work/chosen folder";
        var (id, _) = await rig.Start("build", folder: $"  {folder}  ");
        await rig.Ran(id, 1);
        driver.Current.Report(new Report.ActProposed(new(1, 1, "start"), ActClass.Door, Session.HelperStart, """{"brief":"review"}"""));
        var child = (await rig.Until(m => m.Message.Kind == Requested && m.Message.Subject != id))[^1].Message.Subject;
        await rig.Ran(child, 1);
        driver.Current.End("limited");
        await rig.Ran(child, 2);

        var prepared = rig.Record().Single(Rig.Written(ConfigurationService.Prepared, child));
        var choice = Given.FromBody(prepared.Message.Body);
        Assert.NotEmpty(choice.Queues);
        var profile = Profile.Resolve([SettingsFile.Read(settings, Scope.Machine)], new(), "builder", choice.Cast, automatic: true);
        var effective = profile with { Queues = profile.Queues.Clear() };
        var rows = views.Open(new($"session/{child}")).Rows;
        Assert.All(rows.Where(r => r.Kind == "session"), r => Assert.Equal((new Place("w"), folder), (r.Evidence.Request!.Place, r.Folder)));
        Assert.All(driver.Starts, start => Assert.Equal(rows.Single(r => r.Evidence.Request?.Session == start.Session).Folder, start.Folder));
        var attempt = rows.Single(r => r.Evidence.Attempt?.Attempt == 2);
        Assert.Equal(effective.GivenHash, attempt.Evidence.GivenHash);
        var parent = views.Open(new($"session/{id}")).Rows;
        Assert.Equal(child, parent.Single(r => r.Kind == "act").Evidence.Child);
    }

    [Fact]
    public async Task A_runtime_restart_under_an_open_window_cuts_once_and_live_rows_match_a_fresh_replay()
    {
        var store = new Rig.Recorded();
        var views = new ViewService(store.Broadcasts);
        var changes = new ConcurrentQueue<ChangeMsg>();
        void Paint(Kernel.Read read)
        {
            views.Watch.Row(read);
            if (views.Paint() is { } change) changes.Enqueue(change);
        }
        var driver = new Scripted(Rig.Provider, new TaskCompletionSource().Task, handsBack: false);
        await using var rig = await Rig.Open(store, Rig.Machine(), null, [driver], history: Follow(views.Watch with { Row = Paint })).WaitAsync(Patience.Token);
        var (id, _) = await rig.Start("build", new(Rig.Provider, "asked"));
        await rig.Ran(id, 1);
        driver.Current.Report(new Report.Partial(1, "unfinished"));
        var last = (await rig.Until(Rig.Written(Streamed, id)))[^1];
        var place = new OpenRequest($"session/{id}");
        var opened = views.Open(place);
        var fragment = Assert.Single(opened.Rows, r => r.Kind == "stream");
        Assert.Equal("unfinished", fragment.Text);
        var prepare = rig.Record().Single(Rig.Written(ConfigurationService.Prepared, id));
        var given = Rig.Body(prepare);
        var evidence = Assert.Single(opened.Rows, r => r.Kind == "attempt").Evidence;
        Assert.Equal((given["profileHash"]!.ToString(), given["givenHash"]!.ToString()), (evidence.ProfileHash, evidence.GivenHash));

        await rig.DropRuntime();
        await rig.RestartRuntime().WaitAsync(Patience.Token);
        await rig.Ran(id, 2);
        driver.Current.Report(new Report.Text(2, "continued"));
        driver.Current.End("yielded");
        var settled = (await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson)))[^1];
        var record = rig.Record().Where(m => m.Seq > last.Seq && m.Seq <= settled.Seq && SessionFact.Watched.Contains(m.Message.Kind)).ToArray();
        Assert.Equal(record.Select(m => m.Seq), changes.Select(c => c.Upsert.Single(r => r.Kind == "session").Evidence.Seq));
        Assert.Equal(changes.Select((_, i) => opened.Seq + i + 1), changes.Select(c => c.Seq));
        Assert.Equal(fragment.Id, Assert.Single(changes.SelectMany(c => c.Remove)).Id);
        var rows = views.Open(place).Rows;
        Assert.DoesNotContain(rows, r => r.Kind == "stream");
        Assert.Equal("unfinished", Assert.Single(rows, r => r.Evidence.Entry?.Kind == Entry.Partial).Text);
        Assert.Single(rows, r => r.Evidence.Exit?.Cause == RunCause.Lost);
        Assert.Single(rows, r => r.Evidence.Entry?.Kind == Entry.Continue);
        Assert.Equal("continued", Assert.Single(rows, r => r.Kind == "session").Latest);
        // Home and a short tail still identify the agent after the run parks.
        var header = JsonSerializer.SerializeToElement(rows.Single(r => r.Id == place.Place), Messages.Json);
        Assert.Equal("needsYou", header.GetProperty("section").GetString());
        Assert.Equal(Rig.Provider, header.GetProperty("evidence").GetProperty("resolved").GetProperty("provider").GetString());

        static string Image(IEnumerable<Row> rows) => JsonSerializer.Serialize(rows.OrderBy(r => r.Id));
        var updates = changes.SelectMany(c => c.Upsert).GroupBy(r => r.Id).Select(g => g.Last()).ToDictionary(r => r.Id);
        Assert.Equal(Image(rows.Where(r => updates.ContainsKey(r.Id))), Image(updates.Values));

        // A new kernel assigns the watch a different replay boundary. Only the layout rows
        // are measured there. Compare the evidence, versions and order from the record.
        var replay = new ViewService(store.Broadcasts);
        SnapshotMsg snapshot = null!;
        void CaughtUp(long pos)
        {
            replay.Watch.CaughtUp(pos);
            snapshot = replay.Open(place);
        }
        await using var reopened = await rig.Restart(quit: true, history: Follow(replay.Watch with { CaughtUp = CaughtUp }));
        Assert.Equal(rows.Single(r => r.Kind == "session").Evidence.Seq, snapshot.Rows.Single(r => r.Kind == "session").Evidence.Seq);
        Assert.Equal(rows.Single(r => r.Kind == "page").Children, snapshot.Rows.Single(r => r.Kind == "page").Children);
        Assert.Equal(Image(rows.Where(r => r.Evidence.Seq != 0)), Image(snapshot.Rows.Where(r => r.Evidence.Seq != 0)));
    }
}
