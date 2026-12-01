using System.Globalization;
using System.Text.Json;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using RowAct = Daoris.Kernel.Rows.Act;

namespace Daoris.Work;

/// <summary>The settings this unit owns, as rows the window draws and presses (kind `setting`): one row per act the risk policy classes (`risk/&lt;act&gt;`, its class at the
/// machine as the pick, its source as the detail) and the casting's two numbers (`machine/vacancyHours`, `machine/turnMinutes`, each with its source and *Clear*).
/// A press on a policy row proposes: the owner's picks are laid over the record as it stands and proposed to the policy, which keeps the one standing proposal in its log
/// (`proposal/policy`, a decision card whose held *Accept* is the owner's channel alone, judged by the policy itself and never by this class). Nothing here judges an act.</summary>
sealed class SettingRows
{
    const string Machine = "machine", ProposalId = "proposal/policy";

    readonly Policy policy;
    readonly Casting casting;
    readonly Evidence read;
    readonly object gate = new();
    readonly Dictionary<string, (string Signature, long Version)> made = [];

    public SettingRows(Policy policy, Casting casting, IClock clock)
    {
        this.policy = policy;
        this.casting = casting;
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
        if (!readable) rows.Add(Made(new Row("risk/unreadable", "setting", 0, Text.Of("work.setting.risk.unreadable"), Text.Of("work.setting.risk.unreadable.detail"), RowState.Failed, null, null, null, [], read, [], Shape.Item, "risk")));
        else
        {
            foreach (var kind in Policy.Settable) rows.AddRange(RiskRows(kind, record));
            if (policy.Open() is { } open)
            {
                var (card, changes) = ProposalRow(open);
                rows.AddRange(changes.Select(c => Made(c)));
                rows.Add(Made(card, open.Proposal.Digest));
            }
        }
        foreach (var (name, fallback, _, _) in Casting.Numbers) rows.Add(NumberRow(name, fallback));
        return rows;
    }

    /// <summary>A row takes a version that rises whenever what it holds changes, so the window hears of exactly the rows that moved. What a row is bound to (a proposal's
    /// digest) moves its version too, though its words stay, so a press is bound to the proposal the owner saw.</summary>
    Row Made(Row row, string? bound = null)
    {
        var signature = bound + JsonSerializer.Serialize(row with { Version = 0 });
        lock (gate)
        {
            var version = made.TryGetValue(row.Id, out var last) ? last.Signature == signature ? last.Version : last.Version + 1 : 1;
            made[row.Id] = (signature, version);
            return row with { Version = version };
        }
    }

    static RiskRow? Wanted(string kind, string option) =>
        option is "none" or "owner" ? new RiskRow(kind, Machine, option, null)
        : option.StartsWith("role:", StringComparison.Ordinal) ? new RiskRow(kind, Machine, "role", option[5..]) : null;

    /// <summary>The classes that would take for an act at the machine over this record: a class the seed holds stricter would be overridden by it, so it is not offered;
    /// nor the panel, which answers a brainstorm, never an act.</summary>
    static List<string> Offered(IReadOnlyList<RiskRow> record, string kind)
    {
        var rest = record.Where(r => !(r.Kind == kind && r.Place == Machine)).ToList();
        return [.. new[] { "none", "owner" }.Concat(CastRoles.All.Where(r => r != Panel.Role).Select(r => $"role:{r}"))
            .Where(o => Wanted(kind, o) is { } wanted && Policy.Effective([.. rest, wanted], kind, Machine) == wanted)];
    }

    IEnumerable<Row> RiskRows(string kind, IReadOnlyList<RiskRow> record)
    {
        var decider = Policy.Decider(record, kind, Machine);
        var value = decider is null ? "none" : Value(decider.Value.Row);
        var own = record.Any(r => r.Kind == kind && r.Place == Machine);
        var source = decider is null ? "default" : decider.Value.FromRecord ? "record" : "seed";
        var id = $"risk/{kind}";
        var options = Offered(record, kind);
        if (!options.Contains(value)) options.Add(value);   // what holds now (a role the record names by hand, the seed's own class) stays a choice
        foreach (var option in options)
            yield return Made(new Row($"{id}/{option}", "choice", 0, option.StartsWith("role:", StringComparison.Ordinal) ? Text.Of("work.setting.option.role", new Dictionary<string, string> { ["role"] = option[5..] }) : Text.Of($"work.setting.option.{option}"),
                null, RowState.Idle, null, null, null, [], read, [], Shape.Line, "risk"));
        var form = new FormSpec(new RowAct("set", Say("work.setting.act.set"), false), "value", Say("work.setting.risk.field"), 0, "value", Say("work.setting.risk.pick"), Initial: $"{id}/{value}");
        yield return Made(new Row(id, "setting", 0, Text.Of($"work.kind.{kind}"), Text.Of($"work.setting.risk.source.{source}", new Dictionary<string, string> { ["kind"] = kind }), RowState.Idle, null, null, null,
            own ? [new RowAct("clear", Say("work.setting.act.clear"), false)] : [], read, [.. options.Select(o => $"{id}/{o}")], Shape.Setting, "risk", null, form, value));
    }

    /// <summary>The standing proposal as a decision card: what it changes at the machine, what yes and no do, and where to look. It names no digest and no id.</summary>
    static (Row Card, IReadOnlyList<Row> Changes) ProposalRow(OpenProposal open)
    {
        var evidence = new Evidence("said", open.At, null);
        // Each change is a line of its own whose words carry the act and the class as parts, so the reader's language says both (one level of parts); a place other than the machine is authored.
        var changes = open.Picks.OrderBy(p => p.Kind, StringComparer.Ordinal).ThenBy(p => p.Place, StringComparer.Ordinal).Select(p =>
        {
            var value = p.Row is null ? new Words("work.policy.change.cleared") : Value(p.Row) is var v && v.StartsWith("role:", StringComparison.Ordinal)
                ? new Words("work.setting.option.role", new Dictionary<string, string> { ["role"] = v[5..] }) : new Words($"work.setting.option.{v}");
            var parts = new Dictionary<string, Words> { ["kind"] = new($"work.kind.{p.Kind}"), ["value"] = value };
            var words = p.Place == Machine ? new Words("work.policy.change", null, parts) : new Words("work.policy.change.at", new Dictionary<string, string> { ["place"] = p.Place }, parts);
            return new Row($"{ProposalId}/{p.Kind}/{p.Place}", "proposal-change", 0, new Text(words, null), null, RowState.Idle, null, null, null, [], evidence, [], Shape.Line, "risk");
        }).ToList();
        var card = new Row(ProposalId, "proposal", 0, Text.Of("work.policy.proposal", new Dictionary<string, string> { ["count"] = changes.Count.ToString(CultureInfo.InvariantCulture) }),
            Text.Of("work.policy.proposal.detail"), RowState.NeedsYou, null, open.At, null,
            [new RowAct("accept", Say("work.policy.act.accept"), true), new RowAct("decline", Say("work.policy.act.decline"), false)], evidence, [.. changes.Select(c => c.Id)], Shape.Card, "risk");
        return (card, changes);
    }

    Row NumberRow(string name, double fallback)
    {
        var raw = casting.Setting(name) is { } r && Casting.Valid(name, r) ? r : (double?)null;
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

    /// <summary>A press on an act's class: the owner's picks (the standing proposal's, with this act's replaced) laid over the record as it stands and proposed to the
    /// policy, which keeps them in its log. A class that would not take is refused here rather than proposed; picks that leave the record as it is are no proposal.</summary>
    Words? Propose(Row row, Press press)
    {
        var kind = row.Id["risk/".Length..];
        var (_, record, readable) = policy.Standing();
        if (!readable) return Say(WorkWords.RefusedRow);
        RiskRow? wanted = null;
        if (press.Verb == "set")
        {
            var prefix = row.Id + "/";
            if (Field(press) is not { } picked || !picked.StartsWith(prefix, StringComparison.Ordinal) || !Offered(record, kind).Contains(picked[prefix.Length..])) return Say(WorkWords.RefusedField);
            wanted = Wanted(kind, picked[prefix.Length..]);
        }
        var open = policy.Open();
        var picks = (open?.Picks ?? []).Where(p => !(p.Kind == kind && p.Place == Machine)).Append(new RiskPick(kind, Machine, wanted)).ToList();
        var rows = Policy.Apply(record, picks);
        policy.Replace(open?.Proposal.Id, Policy.Diff(record, rows).Count == 0 ? null : rows);
        return null;
    }

    /// <summary>Accept is the policy's: it takes the standing proposal's id and digest, the policy's own copy, and the channel the press came through, and refuses any but the
    /// owner's. What binds the press to the card the owner saw is its version, which an accept without is refused.</summary>
    async Task<Words?> Settle(Press press, CancellationToken ct)
    {
        if (press.By is not { Kind: ActorKind.Owner } by) return Say(WorkWords.RefusedChannel);
        if (press.Verb == "accept" && press.Version is null) return Say(WorkWords.RefusedVersion);
        if (policy.Open() is not { } open) return Say(WorkWords.RefusedProposal);
        if (press.Verb == "decline") policy.Decline(open.Proposal.Id);
        else await policy.AcceptAsync(open.Proposal.Id, open.Proposal.Digest, by, ct);
        return null;
    }

    Words? Number(Row row, Press press)
    {
        var name = row.Id["machine/".Length..];
        double? value = null;
        if (press.Verb == "set")
        {
            if (!double.TryParse(Field(press)?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) || !Casting.Valid(name, number)) return Say("work.setting.refused.number");
            value = number;
        }
        return casting.WriteSetting(name, value) ? null : Say("work.setting.refused.unreadable");
    }
}
