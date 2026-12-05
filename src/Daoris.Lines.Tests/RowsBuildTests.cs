using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Lines.Tests;

/// <summary>What a rows build reads of the accounts: once, however many lines it draws (each read is a locked read of the accounts file).</summary>
public class RowsBuildTests
{
    sealed class Clock : IClock { public DateTimeOffset Now => DateTimeOffset.UnixEpoch; }

    sealed class Deeds : ILineDeeds
    {
        public int Reads;
        public Task SayAsync(string line, string words, Level level, Actor by, CancellationToken ct) => throw new NotSupportedException();
        public Task StopAsync(string line, Actor by, CancellationToken ct) => throw new NotSupportedException();
        public Task HandOverAsync(string line, string agent, Actor by, CancellationToken ct) => throw new NotSupportedException();
        public Task GoOnAsync(string line, Actor by, CancellationToken ct) => throw new NotSupportedException();
        public Task WithdrawAsync(string line, int word, Actor by, CancellationToken ct) => throw new NotSupportedException();
        public Task RewordAsync(string line, int word, string words, Actor by, CancellationToken ct) => throw new NotSupportedException();
        public Task SendNowAsync(string line, int word, Actor by, CancellationToken ct) => throw new NotSupportedException();
        public Task StopTurnAsync(string line, Actor by, CancellationToken ct) => throw new NotSupportedException();
        public Task FinishAsync(string line, Actor by, CancellationToken ct) => throw new NotSupportedException();
        public LimitView? Limit(string line, LineState state) => null;
        public IReadOnlyList<string> ReadyAgents() { Reads++; return ["stub", "other"]; }
    }

    [Fact]
    public async Task A_rows_build_reads_which_agents_have_a_ready_account_once_for_all_its_lines_and_offers_each_line_the_others()
    {
        var deeds = new Deeds();
        LineState Of(string agent) => LineState.Of([(DateTimeOffset.UnixEpoch, (LineFact)new Started("r", "base", "c", "p", agent, "main")), (DateTimeOffset.UnixEpoch, new PartOpened(1, agent, "a", "a-1", "conv", "start"))]);
        var states = Enumerable.Range(0, 4).Select(i => ($"s{i}", "T", Of("stub"), (IReadOnlyList<(DateTimeOffset, LineFact)>)[], (IReadOnlyList<(string, int, DateTimeOffset)>)[], (IReadOnlyDictionary<int, PartFigures>)new Dictionary<int, PartFigures>(), ((string, Words, DateTimeOffset)?)null, (string?)null)).ToList();
        var rows = new LineRows(() => states, deeds, new Clock(), _ => new Words("actor.job"), () => new HashSet<string>());

        using var stop = new CancellationTokenSource();
        var first = rows.Watch(stop.Token).GetAsyncEnumerator(stop.Token);
        var seen = new List<Row>();
        while (seen.Count < 4 && await first.MoveNextAsync()) { if (first.Current is Upserted { Row.Kind: "line" } u) seen.Add(u.Row); }
        stop.Cancel();

        Assert.Equal(1, deeds.Reads);
        Assert.Equal(["hand-over:other"], seen.Single(r => r.Id == "line/s0").Acts.Where(a => a.Verb.StartsWith(LineRows.HandOver)).Select(a => a.Verb));
    }
}
