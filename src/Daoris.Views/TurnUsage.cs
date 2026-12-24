using Daoris.Runtime;

namespace Daoris.Views;

/// <summary>The <see cref="UsageLedger"/> as rows, each named after the turn that opened it.</summary>
sealed class TurnUsage
{
    readonly UsageLedger ledger = new();
    readonly Dictionary<UsageLedger.Key, Row> rows = [];
    public IEnumerable<Row> Rows => rows.Values;

    public void Apply(Session session, Observation read)
    {
        if (read.Fact is SessionFact.Used used)
        {
            ledger.Report(session.Id, used.Run, used.Turn, used.Usage, read.At);
            return;
        }
        var end = (SessionFact.TurnEnded)read.Fact;
        if (session.Runs.LastOrDefault() is not { } run || run.Run != end.Run) return;
        var key = ledger.Ended(session.Id, end.Run, end.Turn, read.At,
            new(session.Limits.Observed(end), session.Place.Repository, session.Role, end.Ran?.Model), end.Ran?.Account ?? run.Cast.Account);
        var prior = rows.GetValueOrDefault(key);
        rows[key] = new(prior?.Id ?? $"usage/{read.Seq}", "usage", read.Pos, new("usage"), prior?.Since ?? read.At, read.At, new(read.Seq))
        {
            Usage = ledger.Days[key],
        };
    }
}
