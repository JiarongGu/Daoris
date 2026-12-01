using System.Globalization;
using System.Text.Json;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using RowAct = Daoris.Kernel.Rows.Act;

namespace Daoris.Work;

/// <summary>The settings this unit owns, as rows the window draws and presses (kind `setting`): one row per act the risk policy classes (`risk/&lt;act&gt;`, its class at the
/// machine as the pick, its source as the detail) and the casting's two numbers (`machine/vacancyHours`, `machine/turnMinutes`, each with its source and *Clear*).
/// A press on a policy row proposes: the rows the proposal would leave are built over the record, one standing proposal at a time (`proposal/policy`, a decision card
/// whose held *Accept* is the owner's channel alone, judged by the policy itself and never by this class). Nothing here judges an act.</summary>
sealed class SettingRows
{
    const string Machine = "machine", ProposalId = "proposal/policy";
    static readonly string[] Roles = ["permissions", "supervisor"];
    static readonly (string Name, double Default, Func<double, bool> Valid)[] Numbers =
        [("vacancyHours", Casting.DefaultVacancyHours, v => v >= 0), ("turnMinutes", Casting.DefaultTurnMinutes, v => v > 0)];

    readonly Policy policy;
    readonly Casting casting;
    readonly IClock clock;
    readonly Evidence read;
    readonly object gate = new();
    readonly Dictionary<string, (string Signature, long Version)> made = [];
    (Daoris.Work.Proposal Proposal, DateTimeOffset At)? pending;

    public SettingRows(Policy policy, Casting casting, IClock clock)
    {
        this.policy = policy;
        this.casting = casting;
        this.clock = clock;
        read = new Evidence("read", clock.Now, null);
        Source = new WorkRows("setting", Build, Pressed);
    }

    public WorkRows Source { get; }

    public void Refresh() => Source.Refresh();

    static Words Say(string key, params (string Name, string Value)[] args) => WorkWords.Say(key, args);

    static string Value(RiskRow row) => row.Class switch { "none" => "none", "role" => $"role:{row.Role}", _ => "owner" };

    IReadOnlyList<Row> Build()
    {
        var rows = new List<Row>();
        var (_, record, readable) = policy.Standing();
        if (!readable) rows.Add(Made(new Row("risk/unreadable", "setting", 0, Text.Of("work.setting.risk.unreadable"), null, RowState.Failed, null, null, null, [], read, [], Shape.Item, "risk")));
        else
        {
            foreach (var kind in Policy.Settable) rows.AddRange(RiskRows(kind, record));
            lock (gate) if (pending is { } p) rows.Add(Made(ProposalRow(p.Proposal, p.At, record)));
        }
        foreach (var number in Numbers) rows.Add(NumberRow(number.Name, number.Default, number.Valid));
        return rows;
    }

    /// <summary>A row takes a version that rises whenever what it holds changes, so the window hears of exactly the rows that moved.</summary>
    Row Made(Row row)
    {
        var signature = JsonSerializer.Serialize(row with { Version = 0 });
        lock (gate)
        {
            var version = made.TryGetValue(row.Id, out var last) ? last.Signature == signature ? last.Version : last.Version + 1 : 1;
            made[row.Id] = (signature, version);
            return row with { Version = version };
        }
    }

    IEnumerable<Row> RiskRows(string kind, IReadOnlyList<RiskRow> record)
    {
        var effective = Policy.Effective(record, kind, Machine);
        var value = effective is null ? "none" : Value(effective);
        var own = record.Any(r => r.Kind == kind && r.Place == Machine);
        var source = effective is null ? "default" : record.Contains(effective) ? "record" : "seed";
        var id = $"risk/{kind}";
        List<string> options = ["none", "owner", .. Roles.Select(r => $"role:{r}")];
        if (!options.Contains(value)) options.Add(value);   // a role the record names by hand stays a choice
        foreach (var option in options)
            yield return Made(new Row($"{id}/{option}", "choice", 0, option.StartsWith("role:", StringComparison.Ordinal) ? Text.Of("work.setting.option.role", new Dictionary<string, string> { ["role"] = option[5..] }) : Text.Of($"work.setting.option.{option}"),
                null, RowState.Idle, null, null, null, [], read, [], Shape.Line, "risk"));
        var form = new FormSpec(new RowAct("set", Say("work.setting.act.set"), false), "value", Say("work.setting.risk.field"), 0, "value", Say("work.setting.risk.pick"), Initial: $"{id}/{value}");
        yield return Made(new Row(id, "setting", 0, Text.Written(kind), Text.Of($"work.setting.source.{source}"), RowState.Idle, null, null, null,
            own ? [new RowAct("clear", Say("work.setting.act.clear"), false)] : [], read, [.. options.Select(o => $"{id}/{o}")], Shape.Setting, "risk", null, form, value));
    }

    /// <summary>The standing proposal as a decision card: what it changes at the machine, what yes and no do, and where to look.</summary>
    Row ProposalRow(Daoris.Work.Proposal proposal, DateTimeOffset at, IReadOnlyList<RiskRow> record)
    {
        static Dictionary<string, string> Own(IEnumerable<RiskRow> rows) => rows.Where(r => r.Place == Machine).ToDictionary(r => r.Kind, Value);
        var (was, now) = (Own(record), Own(proposal.Rows));
        var changes = was.Keys.Union(now.Keys).Order(StringComparer.Ordinal).Where(k => was.GetValueOrDefault(k) != now.GetValueOrDefault(k))
            .Select(k => $"{k}: {now.GetValueOrDefault(k) ?? "cleared"}").ToList();
        return new Row(ProposalId, "proposal", 0, Text.Of("work.policy.proposal", new Dictionary<string, string> { ["count"] = changes.Count.ToString(CultureInfo.InvariantCulture) }),
            Text.Of("work.policy.proposal.detail", new Dictionary<string, string> { ["changes"] = string.Join("; ", changes), ["digest"] = proposal.Digest[..12] }), RowState.NeedsYou, null, at, null,
            [new RowAct("accept", Say("work.policy.act.accept"), true), new RowAct("decline", Say("work.policy.act.decline"), false)], new Evidence("said", at, null), [], Shape.Card, "risk");
    }

    Row NumberRow(string name, double fallback, Func<double, bool> valid)
    {
        var raw = casting.Setting(name) is { } r && valid(r) ? r : (double?)null;
        var value = (raw ?? fallback).ToString(CultureInfo.InvariantCulture);
        var form = new FormSpec(new RowAct("set", Say("work.setting.act.set"), false), "value", Say($"work.setting.machine.{name}"), 1, Initial: value);
        return Made(new Row($"machine/{name}", "setting", 0, Text.Of($"work.setting.machine.{name}"), Text.Of($"work.setting.source.{(raw is null ? "default" : "file")}"), RowState.Idle, null, null, null,
            raw is null ? [] : [new RowAct("clear", Say("work.setting.act.clear"), false)], read, [], Shape.Setting, Machine, null, form, value));
    }

    static string? Field(Press press) =>
        press.Payload is { ValueKind: JsonValueKind.Object } p && p.TryGetProperty("value", out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    async Task<Words?> Pressed(Row row, Press press, CancellationToken ct)
    {
        try { return row.Id == ProposalId ? await Settle(press, ct) : row.Id.StartsWith("risk/", StringComparison.Ordinal) ? Propose(row, press) : Number(row, press); }
        catch (WorkRefusedException e) { return e.Reason; }
    }

    /// <summary>A press on an act's class: the standing proposal (or the record) with that act's machine row replaced, proposed to the policy. A class the seed
    /// holds stricter would not take, so it is refused here rather than proposed; a result equal to the record is no proposal.</summary>
    Words? Propose(Row row, Press press)
    {
        var kind = row.Id["risk/".Length..];
        var (_, record, readable) = policy.Standing();
        if (!readable) return Say(WorkWords.RefusedRow);
        RiskRow? wanted = null;
        if (press.Verb == "set")
        {
            if (Field(press) is not { } picked || !row.Children.Contains(picked)) return Say(WorkWords.RefusedField);
            var option = picked[(row.Id.Length + 1)..];
            wanted = option.StartsWith("role:", StringComparison.Ordinal) ? new RiskRow(kind, Machine, "role", option[5..]) : new RiskRow(kind, Machine, option, null);
        }
        lock (gate)
        {
            var next = (pending?.Proposal.Rows ?? record).Where(r => !(r.Kind == kind && r.Place == Machine)).Concat(wanted is null ? [] : [wanted]).ToList();
            if (wanted is not null && Policy.Effective(next, kind, Machine) != wanted) return Say("work.setting.refused.seed");
            pending = next.Count == record.Count && !next.Except(record).Any() ? null : (policy.Propose(next), clock.Now);
        }
        Refresh();
        return null;
    }

    /// <summary>Accept is the policy's: it takes the proposal's id and digest and the channel the press came through, and refuses any but the owner's.</summary>
    async Task<Words?> Settle(Press press, CancellationToken ct)
    {
        if (press.By is not { Kind: ActorKind.Owner } by) return Say(WorkWords.RefusedChannel);
        Daoris.Work.Proposal proposal;
        lock (gate)
        {
            if (pending is not { } held) return Say(WorkWords.RefusedProposal);
            proposal = held.Proposal;
            if (press.Verb == "decline") pending = null;
        }
        if (press.Verb == "decline") return null;
        try { await policy.AcceptAsync(proposal.Id, proposal.Digest, by, ct); }
        catch (WorkRefusedException e) { return e.Reason; }
        lock (gate) pending = null;
        return null;
    }

    Words? Number(Row row, Press press)
    {
        var name = row.Id["machine/".Length..];
        var spec = Numbers.First(n => n.Name == name);
        double? value = null;
        if (press.Verb == "set")
        {
            if (!double.TryParse(Field(press)?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) || !double.IsFinite(number) || !spec.Valid(number)) return Say("work.setting.refused.number");
            value = number;
        }
        return casting.WriteSetting(name, value) ? null : Say("work.setting.refused.unreadable");
    }
}
