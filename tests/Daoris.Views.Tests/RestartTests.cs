using System.Collections.Concurrent;
using System.Text.Json;
using Daoris.Configuration;
using Daoris.Runtime;
using Daoris.Runtime.Tests;
using Xunit;
using static Daoris.Runtime.RuntimeService;

namespace Daoris.Views.Tests;

public sealed class RestartTests
{
    [Fact]
    public async Task A_runtime_restart_under_an_open_window_cuts_once_and_live_rows_match_a_fresh_replay()
    {
        var store = new Rig.Recorded();
        var views = new ViewService(store);
        var changes = new ConcurrentQueue<ChangeMsg>();
        var watch = views.Watch with
        {
            Row = read =>
            {
                views.Watch.Row(read);
                if (views.Paint() is { } change) changes.Enqueue(change);
            },
        };
        var driver = new Scripted(Rig.Provider, new TaskCompletionSource().Task, handsBack: false);
        await using var rig = await Rig.Open(store, Rig.Machine(), null, [driver], watch: watch).WaitAsync(Patience.Token);
        var (id, _) = await rig.Start("build", new(Rig.Provider, "asked"));
        await rig.Ran(id, 1);
        driver.Current.Report(new Report.Partial(1, "unfinished"));
        var last = (await rig.Until(Rig.Written(Streamed, id)))[^1];
        var client = new WindowRows((place, reply) => reply(views.Open(place)));
        var place = new OpenRequest($"session/{id}");
        client.Open(place);
        Assert.Equal("unfinished", Assert.Single(client.Rows.Values, r => r.Kind == "stream").Text);
        var prepare = rig.Record().Single(Rig.Written(ConfigurationService.Prepared, id));
        var given = Given.FromBody(prepare.Message.Body);
        var evidence = Assert.Single(client.Rows.Values, r => r.Kind == "attempt").Evidence;
        Assert.Equal((given.ProfileHash, given.GivenHash), (evidence.ProfileHash, evidence.GivenHash));

        await rig.DropRuntime();
        await rig.RestartRuntime().WaitAsync(Patience.Token);
        await rig.Ran(id, 2);
        driver.Current.Report(new Report.Text(2, "continued"));
        driver.Current.End("yielded");
        var settled = (await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson)))[^1];
        var record = rig.Record().Where(m => m.Seq > last.Seq && m.Seq <= settled.Seq && SessionFact.Watched.Contains(m.Message.Kind)).ToArray();
        Assert.Equal(record.Select(m => m.Seq), changes.Select(c => c.Upsert.Single(r => r.Kind == "session").Evidence.Seq));
        foreach (var change in changes)
        {
            Assert.Equal(client.Seq + 1, change.Seq);
            client.Receive(change);
        }
        var rows = client.Rows.Values;
        Assert.DoesNotContain(rows, r => r.Kind == "stream");
        Assert.Equal("unfinished", Assert.Single(rows, r => r.Evidence.Entry?.Kind == Entry.Partial).Text);
        Assert.Single(rows, r => r.Evidence.Exit?.Cause == RunCause.Lost);
        Assert.Single(rows, r => r.Evidence.Entry?.Kind == Entry.Continue);
        Assert.Equal("continued", Assert.Single(rows, r => r.Kind == "session").Latest);
        Assert.Equal((await rig.Call(Context, id)).Reply!.Message.Body, views.Context(id));

        static string Image(IEnumerable<Row> rows) => JsonSerializer.Serialize(rows.OrderBy(r => r.Id), Messages.Json);
        Assert.Equal(Image(views.Open(place).Rows), Image(rows));

        // A new kernel assigns the watch a different replay boundary. Only the layout rows
        // are measured there. Compare the evidence, versions and order from the record.
        var replay = new ViewService(store);
        SnapshotMsg snapshot = null!;
        await using var reopened = await rig.Restart(quit: true, watch: replay.Watch with
        {
            CaughtUp = pos =>
            {
                replay.Watch.CaughtUp(pos);
                snapshot = replay.Open(place);
            },
        });
        Assert.Equal(rows.Single(r => r.Kind == "session").Evidence.Seq, snapshot.Rows.Single(r => r.Kind == "session").Evidence.Seq);
        Assert.Equal(client.Rows[$"place/{place.Place}"].Children, snapshot.Rows.Single(r => r.Kind == "page").Children);
        Assert.Equal(Image(rows.Where(r => r.Evidence.Seq != 0)), Image(snapshot.Rows.Where(r => r.Evidence.Seq != 0)));
    }
}
