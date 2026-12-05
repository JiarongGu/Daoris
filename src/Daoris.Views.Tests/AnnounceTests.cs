using System.Text.Json;
using System.Threading.Channels;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Shenora.Core.Events;
using Shenora.Core.Ipc;
using Xunit;

namespace Daoris.Views.Tests;

/// <summary>What reaches root outside the window: C# decides when to announce (one notice for each new wait, never repeated, none while the window is in front),
/// words it in root's language, and counts the waits not yet shown. The page only draws the toasts.</summary>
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

    static Row Question(string id, long version = 1, RowState state = RowState.NeedsYou, DateTimeOffset? since = null, DateTimeOffset? due = null, string title = "May I merge the feed fix?") =>
        new($"question/{id}", "question", version, Text.Written(title), null, state, null, since ?? Noon, due, [], Known, [], Shape.Card, "x");

    static string Scratch()
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "daoris.json"))) root = Path.GetDirectoryName(root) ?? throw new InvalidOperationException("no repository root above the tests");
        return Path.Combine(root, "_fixtures", "views-announce", Guid.NewGuid().ToString("N")[..8]);
    }

    static async Task Until(ViewService service, Func<Dictionary<string, Row>, bool> shown, string place = "home")
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (true)
        {
            var next = service.Changed();   // taken before the rows are read, so a row that arrives during the read is not missed
            if (shown(service.Compose(place, DateTimeOffset.MinValue, 50))) return;
            await next.WaitAsync(deadline.Token);
        }
    }

    /// <summary>A service over a folder, which a restart reuses; `front` is what the desktop has said (none yet when null).</summary>
    static (ViewService Service, Live Unit, Outside Outside) Started(bool? front, string? folder = null)
    {
        var unit = new Live();
        var outside = new Outside();
        var service = new ViewService(new FakePermits(), [unit], folder ?? Scratch(), new Clock(), _ => { }, Lexicon.Of([typeof(ViewService).Assembly])) { Outside = outside };
        if (front is { } said) service.Front(said);
        service.Viewing("settings");   // not Home, where every wait is shown
        unit.Put(Line());
        return (service, unit, outside);
    }

    /// <summary>What the page draws as the one toast: the row `shell/announce` while a wait is not shown, the place it opens and how many more wait behind it.</summary>
    static string[] Toasts(ViewService service) =>
        service.Compose("settings", service.Since, 50).TryGetValue("shell/announce", out var toast) ? [$"{toast.Opens} and {toast.Figures!["more"]} more"] : [];

    [Fact]
    public async Task A_wait_that_arrives_while_the_window_is_behind_raises_one_notice_in_roots_language_naming_no_id_and_the_taskbar_counts_it()
    {
        var (service, unit, outside) = Started(front: false);
        using var _ = service;
        unit.Put(Question("q1"));
        await Until(service, rows => rows.ContainsKey("question/q1"));

        var said = service.Announce();

        var notice = Assert.Single(outside.Notices);
        Assert.Equal(("Daoris needs you", "Needs you: May I merge the feed fix?", "session/x"), (notice.Headline, notice.Body, notice.Opens));
        Assert.DoesNotContain("q1", notice.Body);
        Assert.Equal((1, "Needs you: 1"), outside.Counts[^1]);
        Assert.Equal(["question/q1"], said.Waits.Select(w => w.Row));

        await Until(service, rows => rows.ContainsKey("preference/language"));
        var root = new Actor("root", ActorKind.Root, null, "root", null, null, "e");
        var pick = JsonSerializer.SerializeToElement(new Dictionary<string, string> { ["value"] = "preference/language/zh-Hans" });
        await service.PressAsync(root, new Press("preference/language", "set", pick, service.Compose("settings", service.Since, 50)["preference/language"].Version), CancellationToken.None);
        unit.Put(Question("q2"));
        await Until(service, rows => rows.ContainsKey("question/q2") && service.Compose("settings", service.Since, 50)["preference/language"].Class == "zh-Hans");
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
        service.Front(true);   // the window comes forward on Settings, which does not show the wait
        service.Announce();
        Assert.Single(outside.Notices);   // the same wait, seen again and the window coming forward: nothing more

        unit.Put(Question("q1", version: 3, RowState.Done));
        await Until(service, rows => !rows.TryGetValue("question/q1", out var q) || q.State == RowState.Done);   // a settled card leaves the list
        service.Front(false);
        service.Announce();
        Assert.Equal(0, outside.Counts[^1].Count);   // ended: the taskbar's count falls
        unit.Put(Question("q1", version: 4));
        await Until(service, rows => rows.TryGetValue("question/q1", out var q) && q.State == RowState.NeedsYou);
        service.Announce();
        Assert.Equal(2, outside.Notices.Count);   // it waits again: that is a new wait
    }

    [Fact]
    public async Task With_the_window_in_front_no_notice_is_raised_and_the_toast_stays_until_the_wait_is_shown_and_then_never_comes_back()
    {
        var (service, unit, outside) = Started(front: true);
        using var _ = service;
        unit.Put(Question("q1"));
        await Until(service, rows => rows.ContainsKey("question/q1"));

        var said = service.Announce();

        Assert.Empty(outside.Notices);
        Assert.Equal(["question/q1"], said.Waits.Select(w => w.Row));   // the toast: on a place that does not show the wait
        Assert.Equal("views.announce.waits", said.Waits[0].Text.Words!.Key);
        Assert.Equal(["session/x and 0 more"], Toasts(service));   // the page's toast is this row
        service.Viewing("session/x");   // the wait's own place shows it
        Assert.Empty(service.Announce().Waits);
        Assert.Empty(Toasts(service));
        service.Viewing("settings");
        Assert.Empty(service.Announce().Waits);   // shown once: never a toast again
        Assert.Equal((1, "Needs you: 1"), outside.Counts[^1]);   // the taskbar says the strip's one count: a shown wait is still waiting
    }

    [Fact]
    public async Task A_wait_shown_on_Home_is_not_counted_again_when_root_leaves_Home_or_the_window_goes_behind()
    {
        var (service, unit, outside) = Started(front: true);
        using var _ = service;
        service.Viewing("home");
        unit.Put(Question("q1"));
        await Until(service, rows => rows.ContainsKey("question/q1"));
        Assert.Empty(service.Announce().Waits);

        service.Viewing("settings");
        Assert.Empty(service.Announce().Waits);   // left Home: nothing comes back as a toast
        service.Front(false);
        service.Announce();
        service.Front(true);
        Assert.Empty(service.Announce().Waits);
        Assert.Empty(outside.Notices);   // and the window going behind noticed nothing it had shown
    }

    [Fact]
    public async Task A_wait_while_the_window_is_behind_is_a_row_the_page_hears_by_the_rows_own_changes_and_a_remount_keeps_it_and_a_click_on_the_notice_opens_it()
    {
        var (service, unit, outside) = Started(front: false);
        using var _ = service;
        var told = new List<(string Type, JsonElement Payload)>();
        var arrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var bus = new EventBus();
        using var subscription = bus.SubscribeToModule(ViewsModule.Name, message =>
        {
            lock (told) { told.Add((message.Type, (JsonElement)message.Payload!)); arrived.SetResult(); arrived = new(TaskCreationOptions.RunContinuationsAsynchronously); }
            return Task.CompletedTask;
        });
        using var module = new ViewsModule(new Seat(service, new Actor("root", ActorKind.Root, null, "root", null, null, "e")), bus);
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
        bool Upserts(JsonElement change, string id) => change.GetProperty("upsert").EnumerateArray().Any(r => r.GetProperty("id").GetString() == id);
        async Task<string[]> Remounted()   // what a page that draws again asks for: the place whole
        {
            var open = await module.HandleMessageAsync(new IpcRequest { Id = "o", Module = ViewsModule.Name, Type = "OPEN", Payload = JsonSerializer.SerializeToElement(new { place = "settings" }) });
            Assert.True(open.Success);
            var rows = ((JsonElement)open.Data!).GetProperty("rows").EnumerateArray().ToDictionary(r => r.GetProperty("id").GetString()!);
            return rows.TryGetValue("shell/announce", out var toast) ? [toast.GetProperty("opens").GetString()!] : [];
        }
        Assert.Empty(await Remounted());

        unit.Put(Question("q1"));
        await outside.Raised.Task.WaitAsync(TimeSpan.FromSeconds(30));
        var notice = Assert.Single(outside.Notices);
        var change = await Told("CHANGE", p => Upserts(p, "shell/announce"));
        Assert.Contains(change.GetProperty("upsert").EnumerateArray(), r => r.GetProperty("id").GetString() == "shell/announce" && r.GetProperty("opens").GetString() == notice.Opens);
        Assert.Equal([notice.Opens], await Remounted());   // a remount on a theme or language change keeps the wait

        service.Go(notice.Opens);   // the desktop's answer to a click on the notice
        Assert.Equal(notice.Opens, (await Told("GOTO", _ => true)).GetProperty("place").GetString());
    }

    [Fact]
    public async Task After_a_restart_a_wait_root_had_seen_raises_no_notice_nothing_is_noticed_before_the_window_is_known_and_a_newer_wait_is_then_noticed()
    {
        var folder = Scratch();
        var (first, unit1, _) = Started(front: false, folder);
        unit1.Put(Question("q1"));
        await Until(first, rows => rows.ContainsKey("question/q1"));
        first.MarkLeft();   // the window closed with q1 standing: the seen mark
        first.Dispose();

        var (service, unit, outside) = Started(front: null, folder);
        using var _ = service;
        unit.Put(Question("q1"));
        unit.Put(Question("q2", since: Noon.AddMinutes(1)));   // arrived after the window closed
        await Until(service, rows => rows.ContainsKey("question/q1") && rows.ContainsKey("question/q2"));

        service.Announce();
        Assert.Empty(outside.Notices);   // whether the window is in front is not known yet

        service.Front(false);
        service.Announce();
        service.Announce();
        Assert.Single(outside.Notices);   // q2 alone: q1 was seen before the restart
    }

    [Fact]
    public async Task A_fault_the_page_catches_is_written_to_the_hosts_log_for_an_agent_to_read()
    {
        var log = new List<string>();
        using var service = new ViewService(new FakePermits(), [new Live()], Scratch(), new Clock(), log.Add, Lexicon.Of([typeof(ViewService).Assembly]));
        using var module = new ViewsModule(new Seat(service, new Actor("root", ActorKind.Root, null, "root", null, null, "e")), new EventBus());

        var answer = await module.HandleMessageAsync(new IpcRequest { Id = "1", Module = ViewsModule.Name, Type = "FAULT", Payload = JsonSerializer.SerializeToElement(new { message = "Maximum update depth exceeded.", stack = "at Frame" }) });

        Assert.True(answer.Success);
        Assert.Contains(log, line => line.Contains("Maximum update depth exceeded.") && line.Contains("at Frame"));
    }

    [Fact]
    public async Task The_window_is_told_in_front_or_behind_and_pulses_only_when_that_moves()
    {
        var (service, _, _) = Started(front: false);
        using var _ = service;
        await Until(service, rows => rows.ContainsKey("line/x") && rows.ContainsKey("preference/language"));
        var next = service.Changed();

        service.Front(false);
        Assert.False(next.IsCompleted);   // the same word again: nothing changed

        service.Front(true);
        Assert.True(next.IsCompleted);
    }

    [Fact]
    public async Task One_toast_names_the_soonest_wait_and_counts_the_rest_and_a_dismiss_counts_every_wait_as_shown_and_only_a_later_wait_is_a_toast_again()
    {
        var (service, unit, outside) = Started(front: true);
        using var _ = service;
        unit.Put(Question("q1", due: Noon.AddMinutes(9), title: "Later one"));
        unit.Put(Question("q2", due: Noon.AddMinutes(2), title: "Sooner one"));
        unit.Put(Question("q3", due: Noon.AddMinutes(5), title: "Middle one"));
        await Until(service, rows => rows.ContainsKey("question/q1") && rows.ContainsKey("question/q2") && rows.ContainsKey("question/q3"));
        service.Announce();

        var toast = service.Compose("settings", service.Since, 50)["shell/announce"];
        Assert.Equal(("Sooner one", 2L, "session/x"), (toast.Title.Words!.Args!["title"], toast.Figures!["more"], toast.Opens));
        Assert.Equal(["dismiss"], toast.Acts.Select(a => a.Verb));
        Assert.DoesNotContain(service.Compose("settings", service.Since, 50).Keys, id => id.StartsWith("announce/", StringComparison.Ordinal));   // no stack of standing toasts

        var root = new Actor("root", ActorKind.Root, null, "root", null, null, "e");
        await service.PressAsync(root, new Press("shell/announce", "dismiss", null, toast.Version), CancellationToken.None);
        Assert.Empty(Toasts(service));
        Assert.Empty(service.Announce().Waits);   // all three counted as shown: none comes back
        Assert.Equal((3, "Needs you: 3"), outside.Counts[^1]);   // and the taskbar still counts what waits

        unit.Put(Question("q4", title: "Fresh one"));
        await Until(service, rows => rows.ContainsKey("question/q4"));
        service.Announce();
        Assert.Equal(["session/x and 0 more"], Toasts(service));
    }

    [Fact]
    public async Task A_switch_by_kind_silences_the_notice_of_that_kind_alone_and_a_session_that_finished_is_noticed_once()
    {
        var (service, unit, outside) = Started(front: false);
        using var _ = service;
        await Until(service, rows => rows.ContainsKey("preference/notify.question"), "settings");
        var root = new Actor("root", ActorKind.Root, null, "root", null, null, "e");
        async Task Set(string name, string value)
        {
            var pick = JsonSerializer.SerializeToElement(new Dictionary<string, string> { ["value"] = $"preference/notify.{name}/{value}" });
            await service.PressAsync(root, new Press($"preference/notify.{name}", "set", pick, 0), CancellationToken.None);
            await Until(service, rows => rows[$"preference/notify.{name}"].Class == value, "settings");
        }
        await Set("question", "off");
        unit.Put(Question("q1"));
        await Until(service, rows => rows.ContainsKey("question/q1"));
        service.Announce();
        Assert.Empty(outside.Notices);   // a question while questions are off
        Assert.Equal(["session/x and 0 more"], Toasts(service));   // the wait itself is still shown, and counted
        Assert.Equal((1, "Needs you: 1"), outside.Counts[^1]);

        unit.Put(Line() with { Version = 2, State = RowState.Done, Since = Noon.AddMinutes(1) });
        await Until(service, rows => rows["line/x"].State == RowState.Done);
        service.Announce();
        service.Announce();
        var done = Assert.Single(outside.Notices);
        Assert.Equal(("Daoris", "Finished: Fix the export feed", "session/x"), (done.Headline, done.Body, done.Opens));
    }
}
