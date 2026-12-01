using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Views.Tests;

/// <summary>The service over rows a fake unit publishes: what Compose chooses for Home and the shell, and the one press Views answers itself.</summary>
public class ViewServiceTests
{
    static readonly DateTimeOffset Noon = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    sealed class Clock(DateTimeOffset now) : IClock { public DateTimeOffset Now { get; set; } = now; }

    sealed class Unit(params Row[] rows) : IRowSource
    {
        public string Kind => "line";
        public async IAsyncEnumerable<RowChange> Watch([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
        {
            foreach (var row in rows) yield return new Upserted(row);
            await Task.Delay(Timeout.Infinite, ct);
        }
        public Task<Answer> PressAsync(Press press, CancellationToken ct) => throw new NotSupportedException();
    }

    static Row Line(string id, RowState state, int minutes) =>
        new(id, "line", 1, Text.Written(id), null, state, null, Noon.AddMinutes(minutes), null, [], new Evidence("read", Noon, null), [], Shape.Line, id["line/".Length..]);

    static string Scratch()
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "daoris.json"))) root = Path.GetDirectoryName(root) ?? throw new InvalidOperationException("no repository root above the tests");
        return Path.Combine(root, "_fixtures", "views-service", Guid.NewGuid().ToString("N")[..8]);
    }

    static async Task<ViewService> Started(Clock clock, params Row[] rows)
    {
        var service = new ViewService([new Unit(rows)], Scratch(), clock, () => { }, _ => { });
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (true)
        {
            var next = service.Changed();   // taken before the rows are read, so a row that arrives during the read is not missed
            if (service.Compose("home", DateTimeOffset.MinValue, 50).ContainsKey(rows[^1].Id)) return service;
            await next.WaitAsync(deadline.Token);
        }
    }

    [Fact]
    public async Task Home_and_the_shell_say_what_they_hold_in_rows_the_page_only_draws()
    {
        var clock = new Clock(Noon);
        using var service = await Started(clock, Line("line/a", RowState.NeedsYou, 1), Line("line/b", RowState.Working, 2));

        var rows = service.Compose("home", service.Since, 50);

        var home = rows["activity/home"];
        Assert.Equal((Shape.Activity, "home", "views.activity.count", "1"), (home.Shape, home.Opens, home.Detail!.Words!.Key, home.Detail.Words.Args!["count"]));
        Assert.Null(rows["activity/asks"].Detail);
        Assert.Equal(RowState.NeedsYou, rows["section/waiting"].State);
        Assert.Equal((Shape.Card, "session/a"), (rows["line/a"].Shape, rows["line/a"].Opens));   // Home draws what waits on the owner as a decision card
        Assert.Equal(Shape.Line, rows["line/b"].Shape);
        Assert.Equal(Shape.Line, service.Compose("session/a", service.Since, 50)["line/a"].Shape);   // and the line's own place draws the line as it is
        Assert.Equal(("home", "home", "asks"), (rows["place/home"].Subject, service.Compose("session/a", service.Since, 50)["place/session/a"].Subject, service.Compose("asks", service.Since, 50)["place/asks"].Subject));   // a place says which activity it belongs to
    }

    sealed class Queue(Row line, Row word) : IRowSource
    {
        public string? Pressed;
        public string Kind => "line";
        public IReadOnlyList<string> Kinds => ["line", "word"];   // one unit serves the rows of two kinds
        public async IAsyncEnumerable<RowChange> Watch([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
        {
            yield return new Upserted(line);
            yield return new Upserted(word);
            await Task.Delay(Timeout.Infinite, ct);
        }
        public Task<Answer> PressAsync(Press press, CancellationToken ct) { Pressed = press.RowId; return Task.FromResult(new Answer(word, null)); }
    }

    [Fact]
    public async Task A_press_on_a_row_goes_to_the_unit_that_serves_its_kind_though_the_unit_publishes_it_under_another_name()
    {
        var clock = new Clock(Noon);
        var word = Line("word/a/1", RowState.Waiting, 1) with { Kind = "word", Subject = "a" };
        var unit = new Queue(Line("line/a", RowState.Working, 0), word);
        using var service = new ViewService([unit], Scratch(), clock, () => { }, _ => { });
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (true)
        {
            var next = service.Changed();   // taken before the rows are read, so a row that arrives during the read is not missed
            if (service.Compose("session/a", DateTimeOffset.MinValue, 50).ContainsKey("word/a/1")) break;
            await next.WaitAsync(deadline.Token);
        }

        var answer = await service.PressAsync(new Actors(Scratch(), clock).Owner, new Press("word/a/1", "remove", null), CancellationToken.None);

        Assert.Equal("word/a/1", unit.Pressed);
        Assert.NotNull(answer.Row);
    }

    [Fact]
    public async Task Pressing_Caught_up_empties_Finished_since_you_left_and_keeps_it_empty()
    {
        var clock = new Clock(Noon);
        using var service = await Started(clock, Line("line/c", RowState.Done, -10), Line("line/d", RowState.Failed, -20));
        Assert.Equal(["line/c", "line/d"], service.Compose("home", service.Since, 50)["section/finished"].Children);
        clock.Now = Noon.AddMinutes(1);

        var answer = await service.PressAsync(new Actors(Scratch(), clock).Owner, new Press("section/finished", HomePlace.CaughtUpVerb, null), CancellationToken.None);

        Assert.Empty(answer.Row!.Children);
        Assert.Empty(service.Compose("home", service.Since, 50)["section/finished"].Children);
        Assert.Equal(["line/c", "line/d"], service.Compose("home", service.Since, 50)["side/earlier"].Children);   // they are earlier now
    }
}
