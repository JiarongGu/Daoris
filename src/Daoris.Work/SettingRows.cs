using System.Globalization;
using System.Text.Json;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using RowAct = Daoris.Kernel.Rows.Act;

namespace Daoris.Work;

/// <summary>The settings this unit owns, as rows the window draws and presses (kind `setting`): one row per act the risk policy classes (`risk/&lt;act&gt;`, its class at the
/// machine as the pick, its source as the detail) and the casting's two numbers (`machine/vacancyHours`, `machine/turnMinutes`, each with its source and *Clear*).
/// A press on a policy row proposes: the owner's picks are laid over the record as it stands and proposed to the policy, which keeps the one standing proposal in its log
/// (`proposal/policy`, a decision card whose held *Accept* is the owner's channel alone, judged by the policy itself and never by this class). The rules of the one ruler
/// for permission asks stand in one list (`rule/&lt;hash&gt;`), each its pattern in a field the owner saves, its answer and scope, who made it and when, its uses and a held
/// *Remove* the owner's channel alone takes. Each builder's casting row offers its harness mode (`mode/&lt;place&gt;/builder`: own, full or ask), the pick written to that
/// row. Nothing here judges an act.</summary>
sealed class SettingRows
{
    const string Machine = "machine", ProposalId = "proposal/policy", Answering = "answer:", Roles = "roles";

    readonly Policy policy;
    readonly Casting casting;
    readonly Evidence read;
    readonly Func<string?, Words> who;
    readonly Func<string?, IReadOnlyList<string>> reviewers;
    readonly object gate = new();
    readonly Dictionary<string, (string Signature, long Version)> made = [];

    public SettingRows(Policy policy, Casting casting, IClock clock, Func<string?, Words> who, Func<string?, IReadOnlyList<string>> reviewers)
    {
        this.policy = policy;
        this.casting = casting;
        this.who = who;
        this.reviewers = reviewers;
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
        var (_, record, rules, readable) = policy.Standing();
        if (!readable) rows.Add(Made(new Row("risk/unreadable", "setting", 0, Text.Of(WorkWords.Unreadable), Text.Of("work.setting.risk.unreadable.detail"), RowState.Failed, null, null, null, [], read, [], Shape.Item, "risk")));
        else
        {
            foreach (var kind in Policy.Settable) rows.AddRange(RiskRows(kind, record));
            rows.AddRange(RuleRows(rules));
            if (policy.Open() is { } open)
            {
                var (card, changes) = ProposalRow(open);
                rows.AddRange(changes.Select(c => Made(c)));
                rows.Add(Made(card, open.Proposal.Digest));
            }
        }
        foreach (var (name, fallback, _, _) in Casting.Numbers) rows.Add(NumberRow(name, fallback));
        if (casting.Read() is { Readable: true } table)
            foreach (var holder in table.Rows.Where(r => r.Role == CastRoles.Builder)) rows.AddRange(ModeRows(holder));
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
            yield return Made(new Row($"{id}/{option}", "choice", 0, new Text(Option(option), null),
                null, RowState.Idle, null, null, null, [], read, [], Shape.Line, "risk"));
        var form = new FormSpec(new RowAct("set", Say("work.setting.act.set"), false), "value", Say("work.setting.risk.field"), 0, "value", Say("work.setting.risk.pick"), Initial: $"{id}/{value}");
        yield return Made(new Row(id, "setting", 0, Text.Of($"work.kind.{kind}"), Text.Of($"work.setting.risk.source.{source}", new Dictionary<string, string> { ["kind"] = kind }), RowState.Idle, null, null, null,
            own ? [new RowAct("clear", Say("work.setting.act.clear"), false)] : [], read, [.. options.Select(o => $"{id}/{o}")], Shape.Setting, "risk", null, form, value));
        if (!Policy.Pathed.Contains(kind)) yield break;
        // The files that make an act of this kind count: a glob a line, the row at the machine applying to an act only where one of its paths matches (none: every act).
        var paths = string.Join('\n', record.FirstOrDefault(r => r.Kind == kind && r.Place == Machine)?.Paths ?? []);
        var label = new Words("work.setting.risk.paths", null, new Dictionary<string, Words> { ["kind"] = new($"work.kind.{kind}") });
        yield return Made(new Row($"{id}/paths", "setting", 0, new Text(label, null), null, RowState.Idle, null, null, null, [], read, [], Shape.Setting, "risk", null,
            new FormSpec(new RowAct("set", Say("work.setting.act.set"), false), WorkRows.PatternField, Say("work.setting.risk.paths.field"), 3, Initial: paths), paths));
    }

    static string RuleId(AskRule rule) =>
        "rule/" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes($"{rule.Role}\n{rule.Place}\n{rule.Pattern}")))[..12].ToLowerInvariant();

    /// <summary>The rules of the one ruler, one list: each labelled with its pattern and its answer for its role in its scope, as the card's "always" said it; who
    /// made it (Daoris's default for a seed), its uses and the last, which is the row's time (the window draws it in the reader's own time); its pattern in a field
    /// the owner's channel saves; the items of one menu setting each other answer (allowed, the owner, a role cast at its place); and a held *Remove*.</summary>
    IEnumerable<Row> RuleRows(IReadOnlyList<AskRule> rules)
    {
        var cast = rules.Select(r => r.Place).Distinct().ToDictionary(p => p, p => reviewers(p));   // one casting read a place
        return rules.Select(r =>
        {
            var detail = new Words(r.Used is null ? WorkWords.RuleUnused : WorkWords.RuleDetail, new Dictionary<string, string> { ["uses"] = r.Uses.ToString(CultureInfo.InvariantCulture) },
                new Dictionary<string, Words> { ["by"] = r.By == Policy.Seeded ? new Words(WorkWords.RuleSeed) : who(r.By) });
            var answers = new[] { Policy.Allow, Policy.Owner }.Concat(cast[r.Place].Select(x => Policy.Reviewed + x)).Where(a => a != r.Answer)
                .Select(a => new RowAct(Answering + a, new Words(WorkWords.RuleAnswerAct, null, new Dictionary<string, Words> { ["answer"] = WorkRows.AnswerWords(a) }), true,
                    Menu: Say(WorkWords.RuleAnswerMenu)));
            return Made(new Row(RuleId(r), "rule", 0, new Text(WorkRows.RuleWords(r.Answer, r.Role, r.Place, pattern: r.Pattern), null), new Text(detail, null),
                RowState.Idle, null, r.Used, null, [.. answers, new RowAct("remove", Say(WorkWords.RuleRemove), true)], read, [], Shape.Setting, "risk",
                Form: WorkRows.PatternForm(new RowAct("set", Say(WorkWords.RuleSet), false), [r.Pattern])));
        });
    }

    /// <summary>A risk option in words: a role by the one wording of a role, never its id.</summary>
    static Words Option(string option) => option.StartsWith("role:", StringComparison.Ordinal)
        ? new Words("work.setting.option.role", null, new Dictionary<string, Words> { ["role"] = Wording.Role(option[5..]) }) : new Words($"work.setting.option.{option}");

    /// <summary>The standing proposal as a decision card: what it changes at the machine, what yes and no do, and where to look. It names no digest and no id.</summary>
    static (Row Card, IReadOnlyList<Row> Changes) ProposalRow(OpenProposal open)
    {
        var evidence = new Evidence("said", open.At, null);
        // Each change is a line of its own whose words carry the act, the class and a place other than the machine as parts (a role in the class one level down), so the reader's language says them all.
        var changes = open.Picks.OrderBy(p => p.Kind, StringComparer.Ordinal).ThenBy(p => p.Place, StringComparer.Ordinal).Select(p =>
        {
            var parts = new Dictionary<string, Words> { ["kind"] = new($"work.kind.{p.Kind}"), ["value"] = p.Row is null ? new Words("work.policy.change.cleared") : Option(Value(p.Row)) };
            if (p.Place != Machine) parts["place"] = Wording.Place(p.Place);
            var paths = p.Place == Machine && p.Row?.Paths is { Count: > 0 } globs ? string.Join(", ", globs) : null;   // a row for some files only says which
            var words = new Words(paths is not null ? "work.policy.change.paths" : p.Place == Machine ? "work.policy.change" : "work.policy.change.at", paths is null ? null : new Dictionary<string, string> { ["paths"] = paths }, parts);
            return new Row($"{ProposalId}/{p.Kind}/{p.Place}", "proposal-change", 0, new Text(words, null), null, RowState.Idle, null, null, null, [], evidence, [], Shape.Line, "risk");
        }).ToList();
        var card = new Row(ProposalId, "proposal", 0, Text.Of("work.policy.proposal", new Dictionary<string, string> { ["count"] = changes.Count.ToString(CultureInfo.InvariantCulture) }),
            Text.Of("work.policy.proposal.detail"), RowState.NeedsYou, null, open.At, null,
            [new RowAct("accept", Say("work.policy.act.accept"), true), new RowAct("decline", Say("work.policy.act.decline"), false)], evidence, [.. changes.Select(c => c.Id)], Shape.Card, "risk");
        return (card, changes);
    }

    /// <summary>A builder's casting row's harness mode, its role and place in the reader's words, its holder the detail.</summary>
    IEnumerable<Row> ModeRows(Holder holder)
    {
        var id = $"mode/{holder.Place}/{holder.Role}";
        foreach (var mode in CastRoles.Modes)
            yield return Made(new Row($"{id}/{mode}", "choice", 0, Text.Of($"mode.{mode}"), null, RowState.Idle, null, null, null, [], read, [], Shape.Line, Roles));
        var label = new Words("work.setting.mode", null, new Dictionary<string, Words> { ["role"] = Wording.Role(holder.Role), ["place"] = Wording.Place(holder.Place) });
        var form = new FormSpec(new RowAct("set", Say("work.setting.act.set"), false), "value", label, 0, "value", Say("work.setting.mode.pick"), Initial: $"{id}/{holder.Mode}");
        yield return Made(new Row(id, "setting", 0, new Text(label, null), Text.Of("work.setting.mode.holder", new Dictionary<string, string> { ["agent"] = holder.Agent }), RowState.Idle, null, null, null,
            [], read, [.. CastRoles.Modes.Select(m => $"{id}/{m}")], Shape.Setting, Roles, null, form, holder.Mode));
    }

    /// <summary>The pick of a builder row's mode, written to that row as it stands (own as no mode at all).</summary>
    Words? Mode(Row row, Press press)
    {
        if (press.By is not { Kind: ActorKind.Owner }) return Say(WorkWords.RefusedChannel);   // as Accept and Remove
        var (place, role) = (row.Id["mode/".Length..row.Id.LastIndexOf('/')], row.Id[(row.Id.LastIndexOf('/') + 1)..]);
        if (Field(press) is not { } picked || !picked.StartsWith(row.Id + "/", StringComparison.Ordinal) || !CastRoles.Modes.Contains(picked[(row.Id.Length + 1)..])) return Say(WorkWords.RefusedField);
        if (casting.Read().Rows.FirstOrDefault(r => r.Place == place && r.Role == role) is not { } h) return Say(WorkWords.RefusedRow);
        return casting.Write(place, [(role, new Casted(h.Agent, h.Account, h.Model, h.Effort, picked[(row.Id.Length + 1)..]))]) ? null : Say("work.setting.refused.unreadable");
    }

    Row NumberRow(string name, double fallback)
    {
        var raw = casting.Setting(name) is { } r && Casting.Valid(name, r) ? r : (double?)null;
        var value = (raw ?? fallback).ToString(CultureInfo.InvariantCulture);
        var form = new FormSpec(new RowAct("set", Say("work.setting.act.set"), false), "value", Say($"work.setting.machine.{name}"), 1, Initial: value);
        return Made(new Row($"machine/{name}", "setting", 0, Text.Of($"work.setting.machine.{name}"), Text.Of($"work.setting.source.{(raw is null ? "default" : "file")}"), RowState.Idle, null, null, null,
            raw is null ? [] : [new RowAct("clear", Say("work.setting.act.clear"), false)], read, [], Shape.Setting, Machine, null, form, value));
    }

    static string? Field(Press press, string key = "value") =>
        press.Payload is { ValueKind: JsonValueKind.Object } p && p.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    async Task<Words?> Pressed(Row row, Press press, CancellationToken ct)
    {
        try { return row.Id == ProposalId || row.Kind == "rule" ? await Settle(row, press, ct) : row.Id.StartsWith("risk/", StringComparison.Ordinal) ? Propose(row, press) : row.Id.StartsWith("mode/", StringComparison.Ordinal) ? Mode(row, press) : Number(row, press); }
        catch (WorkRefusedException e) { return e.Reason; }
    }

    /// <summary>A press on an act's class: the owner's picks (the standing proposal's, with this act's replaced) laid over the record as it stands and proposed to the
    /// policy, which keeps them in its log. A class that would not take is refused here rather than proposed; picks that leave the record as it is are no proposal.</summary>
    Words? Propose(Row row, Press press)
    {
        var paths = row.Id.EndsWith("/paths", StringComparison.Ordinal);
        var kind = row.Id["risk/".Length..(paths ? ^"/paths".Length : ^0)];
        var (_, record, _, readable) = policy.Standing();
        if (!readable) return Say(WorkWords.RefusedRow);
        if (paths)   // the globs, a line each: the row at the machine with them (an owner row where it had none); none typed, none kept
        {
            var typed = Field(press, WorkRows.PatternField)?.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct().ToList();
            return typed is null ? Say(WorkWords.RefusedField) : Pick(kind, record, have => (have ?? new RiskRow(kind, Machine, "owner", null)) with { Paths = typed.Count == 0 ? null : typed });
        }
        string? option = null;
        if (press.Verb == "set")
        {
            var prefix = row.Id + "/";
            if (Field(press) is not { } picked || !picked.StartsWith(prefix, StringComparison.Ordinal) || !Offered(record, kind).Contains(picked[prefix.Length..])) return Say(WorkWords.RefusedField);
            option = picked[prefix.Length..];
        }
        return Pick(kind, record, have => option is null ? null : Wanted(kind, option)! with { Paths = have?.Paths });   // a class pick keeps the row's paths
    }

    /// <summary>The owner's pick at an act's row at the machine, made of the row as the standing proposal would leave it (null clears it): laid over the standing proposal's
    /// picks and over the record as it stands, then proposed; picks that leave the record as it is are no proposal.</summary>
    Words? Pick(string kind, IReadOnlyList<RiskRow> record, Func<RiskRow?, RiskRow?> make)
    {
        var open = policy.Open();
        var have = Policy.Apply(record, open?.Picks ?? []).FirstOrDefault(r => r.Kind == kind && r.Place == Machine);
        var picks = (open?.Picks ?? []).Where(p => !(p.Kind == kind && p.Place == Machine)).Append(new RiskPick(kind, Machine, make(have))).ToList();
        var rows = Policy.Apply(record, picks);
        policy.Replace(open?.Proposal.Id, Policy.Diff(record, rows).Count == 0 ? null : rows);
        return null;
    }

    /// <summary>Accept is the policy's: it takes the standing proposal's id and digest, the policy's own copy, and the channel the press came through, and refuses any but the
    /// owner's. What binds the press to the card the owner saw is its version, which an accept without is refused. A rule's held *Remove* is the owner's channel's alone too.</summary>
    async Task<Words?> Settle(Row row, Press press, CancellationToken ct)
    {
        if (press.By is not { Kind: ActorKind.Owner } by) return Say(WorkWords.RefusedChannel);
        if (row.Kind == "rule")
        {
            if (policy.Standing().Rules.FirstOrDefault(r => RuleId(r) == row.Id) is not { } rule) return Say(WorkWords.RefusedRow);
            var typed = press.Payload is { ValueKind: JsonValueKind.Object } p && p.TryGetProperty(WorkRows.PatternField, out var v) ? v.GetString()?.Trim() : null;
            var answer = press.Verb.StartsWith(Answering, StringComparison.Ordinal) ? press.Verb[Answering.Length..] : null;
            var pattern = press.Verb == "set" ? Policy.Checked(typed ?? "") : null;
            Func<AskRule?, AskRule?> change = press.Verb == "remove" ? _ => null   // each a change of the record's own copy, its uses counted once
                : stored => stored! with { Pattern = pattern ?? stored.Pattern, Answer = answer ?? stored.Answer, By = by.Id };
            await policy.RuleAsync(rule, change, by.Id, ct);
            return null;
        }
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
