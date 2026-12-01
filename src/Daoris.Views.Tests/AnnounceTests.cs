using System.Text.Json;
using System.Threading.Channels;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Shenora.Core.Events;
using Shenora.Core.Ipc;
using Xunit;

namespace Daoris.Views.Tests;

/// <summary>What reaches the owner outside the window: C# decides when to announce (one notice for each new wait, never repeated, none while the window is in front),
/// words it in the owner's language, and counts the waits not yet shown. The page only draws the toasts.</summary>
public class AnnounceTests
{
    static readonly DateTimeOffset Noon = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    sealed class Clock : IClock { public DateTimeOffset Now => Noon; }

    /// <summary>A unit whose rows the test publishes, one by one.</summary>
    sealed class Live : IRowSource
    {
        readonly Channel<RowChange> changes = Channel.CreateUnbounded<RowChange>();
        public string Kind => "line";
        public void Put(Row row) => changes.Writer.TryWrite(new Upserted(row));
        public void Drop(Row row) => changes.Writer.TryWrite(new Removed(row.Id, row.Version));
        public async IAsyncEnumerable<RowChange> Watch([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
        {
            await foreach (var change in changes.Reader.ReadAllAsync(ct)) yield return change;
        }
        public Task<Answer> PressAsync(Press press, CancellationToken ct) => throw new NotSupportedException();
    }

    sealed class Outside : IOutside
    {
        public readonly List<Notice> Notices = [];
        public readonly List<(int Count, string Words)> Counts = [];
        public readonly TaskCompletionSource Raised = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public void Notice(Notice notice) { Notices.Add(notice); Raised.TrySetResult(); }
        public void Count(int waiting, string words) => Counts.Add((waiting, words));
    }

    static readonly Evidence Known = new("read", Noon, null);

    static Row Line() => new("line/x", "line", 1, Text.Written("Fix the export feed"), null, RowState.Working, null, Noon, null, [], Known, [], Shape.Line, "x");

    static Row Question(string id, long version = 1, RowState state = RowState.NeedsYou) =>
        new($"question/{id}", "question", version, Text.Written("May I merge the feed fix?"), null, state, null, Noon, null, [], Known, [], Shape.Card, "x");

    static string Scratch()
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "daoris.json"))) root = Path.GetDirectoryName(root) ?? throw new InvalidOperationException("no repository root above the tests");
        return Path.Combine(root, "_fixtures", "views-announce", Guid.NewGuid().ToString("N")[..8]);
    }

    static async Task Until(ViewService service, Func<Dictionary<string, Row>, bool> shown)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (true)
        {
            var next = service.Changed();   // taken before the rows are read, so a row that arrives during the read is not missed
            if (shown(service.Compose("home", DateTimeOffset.MinValue, 50))) return;
            await next.WaitAsync(deadline.Token);
        }
    }

    static (ViewService Service, Live Unit, Outside Outside) Started(bool front)
    {
        var unit = new Live();
        var outside = new Outside();
        var service = new ViewService([unit], Scratch(), new Clock(), _ => { }, Lexicon.Of([typeof(ViewService).Assembly])) { Outside = outside };
        service.Front(front);
        service.Viewing("studio");   // not Home, where every wait is shown
        unit.Put(Line());
        return (service, unit, outside);
    }

    [Fact]
    public async Task A_wait_that_arrives_while_the_window_is_behind_raises_one_notice_in_the_owners_language_naming_no_id_and_the_taskbar_counts_it()
    {
        var (service, unit, outside) = Started(front: false);
        using var _ = service;
        unit.Put(Question("q1"));
        await Until(service, rows => rows.ContainsKey("question/q1"));

        var said = service.Announce();

        var notice = Assert.Single(outside.Notices);
        Assert.Equal(("Daoris needs you", "Waiting on you: May I merge the feed fix?", "session/x"), (notice.Headline, notice.Body, notice.Opens));
        Assert.DoesNotContain("q1", notice.Body);
        Assert.Equal((1, "1 waiting on you"), outside.Counts[^1]);
        Assert.Equal(["question/q1"], said.Waits.Select(w => w.Row));

        await Until(service, rows => rows.ContainsKey("preference/language"));
        var owner = new Actor("owner", ActorKind.Owner, null, "owner", null, null, null, "e");
        var pick = JsonSerializer.SerializeToElement(new Dictionary<string, string> { ["value"] = "preference/language/zh-Hans" });
        await service.PressAsync(owner, new Press("preference/language", "set", pick, service.Compose("settings/language", service.Since, 50)["preference/language"].Version), CancellationToken.None);
        unit.Put(Question("q2"));
        await Until(service, rows => rows.ContainsKey("question/q2") && service.Compose("settings/language", service.Since, 50)["preference/language"].Class == "zh-Hans");
        service.Announce();
        Assert.Equal(("Daoris 需要你", "等你处理：May I merge the feed fix?"), (outside.Notices[^1].Headline, outside.Notices[^1].Body));
    }

    [Fact]
    public async Task A_wait_is_noticed_once_however_often_its_row_changes_and_again_only_after_it_ended()
    {
        var (service, unit, outside) = Started(front: false);
        using var _ = service;
        unit.Put(Question("q1"));
        await Until(service, rows => rows.ContainsKey("question/q1"));
        service.Announce();

        service.Announce();
        unit.Put(Question("q1", version: 2));
        await Until(service, rows => rows["question/q1"].Version == 2);
        service.Announce();
        Assert.Single(outside.Notices);   // the same wait, seen again

        unit.Put(Question("q1", version: 3, RowState.Done));
        await Until(service, rows => rows["question/q1"].State == RowState.Done);
        service.Announce();
        Assert.Equal(0, outside.Counts[^1].Count);   // ended: the taskbar's count falls
        unit.Put(Question("q1", version: 4));
        await Until(service, rows => rows["question/q1"].State == RowState.NeedsYou);
        service.Announce();
        Assert.Equal(2, outside.Notices.Count);   // it waits again: that is a new wait
    }

    [Fact]
    public async Task With_the_window_in_front_no_notice_is_raised_and_the_toast_stays_until_the_wait_is_shown()
    {
        var (service, unit, outside) = Started(front: true);
        using var _ = service;
        unit.Put(Question("q1"));
        await Until(service, rows => rows.ContainsKey("question/q1"));

        var said = service.Announce();

        Assert.Empty(outside.Notices);
        Assert.Equal(["question/q1"], said.Waits.Select(w => w.Row));   // the toast: on a place that does not show the wait
        Assert.Equal("views.announce.waits", said.Waits[0].Text.Words!.Key);
        service.Viewing("session/x");   // the wait's own place shows it
        Assert.Empty(service.Announce().Waits);
        Assert.Equal(0, outside.Counts[^1].Count);
    }

    [Fact]
    public async Task Through_the_module_a_wait_while_the_window_is_behind_is_noticed_and_told_to_the_page_and_a_click_on_the_notice_opens_it()
    {
        var (service, unit, outside) = Started(front: true);
        using var _ = service;
        var told = new List<(string Type, JsonElement Payload)>();
        var arrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var bus = new EventBus();
        using var subscription = bus.SubscribeToModule(ViewsModule.Name, message =>
        {
            lock (told) { told.Add((message.Type, (JsonElement)message.Payload!)); arrived.SetResult(); arrived = new(TaskCreationOptions.RunContinuationsAsynchronously); }
            return Task.CompletedTask;
        });
        using var module = new ViewsModule(new Seat(service, new Actor("owner", ActorKind.Owner, null, "owner", null, null, null, "e")), bus);
        async Task<JsonElement> Told(string type, Func<JsonElement, bool> accept)
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            while (true)
            {
                Task next;
                lock (told)
                {
                    next = arrived.Task;   // taken before the look, so an event that arrives during it is not missed
                    if (told.FirstOrDefault(t => t.Type == type && accept(t.Payload)) is { Type: not null } found) return found.Payload;
                }
                await next.WaitAsync(deadline.Token);
            }
        }

        var look = await module.HandleMessageAsync(new IpcRequest { Id = "1", Module = ViewsModule.Name, Type = "LOOK", Payload = JsonSerializer.SerializeToElement(new { front = false }) });
        Assert.True(look.Success);
        unit.Put(Question("q1"));

        await outside.Raised.Task.WaitAsync(TimeSpan.FromSeconds(30));
        var notice = Assert.Single(outside.Notices);
        var waits = await Told("ANNOUNCE", p => p.GetProperty("waits").GetArrayLength() == 1);
        Assert.Equal(notice.Opens, waits.GetProperty("waits")[0].GetProperty("opens").GetString());
        service.Go(notice.Opens);   // the desktop's answer to a click on the notice
        Assert.Equal(notice.Opens, (await Told("GOTO", _ => true)).GetProperty("place").GetString());
    }

    [Fact]
    public async Task A_wait_noticed_behind_the_window_stays_unshown_until_the_window_comes_in_front_on_a_place_that_shows_it()
    {
        var (service, unit, outside) = Started(front: false);
        using var _ = service;
        unit.Put(Question("q1"));
        await Until(service, rows => rows.ContainsKey("question/q1"));
        service.Announce();

        service.Front(true);   // in front, but on Studio, which does not show it
        Assert.Single(service.Announce().Waits);
        service.Viewing("home");   // Home draws every wait the owner has
        Assert.Empty(service.Announce().Waits);
        Assert.Single(outside.Notices);   // coming forward raised nothing more
    }
}
