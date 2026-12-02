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
    readonly MachineCasting? machine;
    readonly Func<string?, Words> who;
    readonly Func<string?, IReadOnlyList<string>> reviewers;
    readonly object gate = new();
    readonly Dictionary<string, (string Signature, long Version)> made = [];

    public SettingRows(Policy policy, Casting casting, IClock clock, Func<string?, Words> who, Func<string?, IReadOnlyList<string>> reviewers, MachineCasting? machine = null)
    {
        this.machine = machine;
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
        {
            foreach (var role in machine?.Roles ?? []) rows.AddRange(CastRows(role, table.Rows.FirstOrDefault(r => r.Role == role && r.Place == Machine)));
            foreach (var holder in table.Rows.Where(r => r.Role == CastRoles.Builder || !(CastRoles.All.Contains(r.Role) || r.Role == Intake.Role))) rows.AddRange(ModeRows(holder));
        }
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

    /// <summary>The classes the owner may pick for an act, none and owner and each role but the panel, which answers a brainstorm, never an act.</summary>
    static List<string> Offered() => ["none", "owner", .. CastRoles.All.Where(r => r != Panel.Role).Select(r => $"role:{r}")];

    /// <summary>The row at the machine that names files for a kind (the first), where the record has one.</summary>
    static RiskRow? PathRow(IEnumerable<RiskRow> rows, string kind) => rows.FirstOrDefault(r => r.Kind == kind && r.Place == Machine && r.Paths is { Count: > 0 });

    /// <summary>An act's class, as its own entry: each class a choice and the setting row naming the one that holds now. The act's entry is the row without paths; a kind that
    /// names the files it changes has a second entry for its row with paths (which beats the first for a change that touches them), and the files that row names, a line a glob.</summary>
    IEnumerable<Row> RiskRows(string kind, IReadOnlyList<RiskRow> record)
    {
        var pathless = record.Where(r => r.Paths is not { Count: > 0 }).ToList();
        var decider = Policy.Effective(pathless, kind, Machine);
        var source = decider is null ? "default" : "record";
        foreach (var row in Entry($"risk/{kind}", decider, pathless.Any(r => r.Kind == kind && r.Place == Machine),
            Text.Of($"work.kind.{kind}"), Text.Of($"work.setting.risk.source.{source}", new Dictionary<string, string> { ["kind"] = kind }))) yield return row;
        if (!Policy.Pathed.Contains(kind)) yield break;
        var named = PathRow(record, kind);
        var files = string.Join('\n', named?.Paths ?? []);
        if (named is not null)
            foreach (var row in Entry($"risk/{kind}/paths", named, true, new Text(new Words("work.setting.risk.paths", new Dictionary<string, string> { ["paths"] = string.Join(", ", named.Paths!) },
                new Dictionary<string, Words> { ["kind"] = new($"work.kind.{kind}") }), null), null)) yield return row;
        yield return Made(new Row($"risk/{kind}/paths/files", "setting", 0, Text.Of("work.setting.risk.paths.field"), null, RowState.Idle, null, null, null, [], read, [], Shape.Setting, "risk", null,
            new FormSpec(new RowAct("set", Say("work.setting.act.set"), false), WorkRows.PatternField, Say("work.setting.risk.paths.field"), 3, Initial: files), files));
    }

    IEnumerable<Row> Entry(string id, RiskRow? decider, bool own, Text title, Text? detail)
    {
        var value = decider is null ? "none" : Value(decider);
        var options = Offered();
        if (!options.Contains(value)) options.Add(value);   // what holds now (a role the record names by hand) stays a choice
        foreach (var option in options)
            yield return Made(new Row($"{id}/{option}", "choice", 0, new Text(Option(option), null),
                null, RowState.Idle, null, null, null, [], read, [], Shape.Line, "risk"));
        var form = new FormSpec(new RowAct("set", Say("work.setting.act.set"), false), "value", Say("work.setting.risk.field"), 0, "value", Say("work.setting.risk.pick"), Initial: $"{id}/{value}");
        yield return Made(new Row(id, "setting", 0, title, detail, RowState.Idle, null, null, null,
            own ? [new RowAct("clear", Say("work.setting.act.clear"), false)] : [], read, [.. options.Select(o => $"{id}/{o}")], Shape.Setting, "risk", null, form, value));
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
            var paths = p.Place == Machine && p.Paths is { Count: > 0 } globs ? string.Join(", ", globs) : null;   // a row for some files only says which
            var words = new Words(paths is not null ? "work.policy.change.paths" : p.Place == Machine ? "work.policy.change" : "work.policy.change.at", paths is null ? null : new Dictionary<string, string> { ["paths"] = paths }, parts);
            return new Row($"{ProposalId}/{p.Kind}/{p.Place}" + (p.Paths is null ? "" : "/" + string.Join(",", p.Paths)), "proposal-change", 0, new Text(words, null), null, RowState.Idle, null, null, null, [], evidence, [], Shape.Line, "risk");
        }).ToList();
        var card = new Row(ProposalId, "proposal", 0, Text.Of("work.policy.proposal", new Dictionary<string, string> { ["count"] = changes.Count.ToString(CultureInfo.InvariantCulture) }),
            Text.Of("work.policy.proposal.detail"), RowState.NeedsYou, null, open.At, null,
            [new RowAct("accept", Say("work.policy.act.accept"), true), new RowAct("decline", Say("work.policy.act.decline"), false)], evidence, [.. changes.Select(c => c.Id)], Shape.Card, "risk");
        return (card, changes);
    }

    /// <summary>The form that casts a role at the machine outside set-up: its agent with one of its accounts, each pick a line, the holder now (or that none is) the detail; it names no role of its own.</summary>
    IEnumerable<Row> CastRows(string role, Holder? held)
    {
        var id = $"cast/{Machine}/{role}";
        var offers = machine!.Offers();
        foreach (var o in offers)
            yield return Made(new Row($"{id}/{o.Agent}/{o.Account}", "choice", 0, o.Name is null ? Text.Of("work.setting.cast.any", new Dictionary<string, string> { ["agent"] = o.Agent }) : Text.Of("work.setting.cast.pick", new Dictionary<string, string> { ["agent"] = o.Agent, ["account"] = o.Name }),
                null, RowState.Idle, null, null, null, [], read, [], Shape.Line, Roles));
        var label = new Words("work.setting.cast", null, new Dictionary<string, Words> { ["role"] = Wording.Role(role) });
        var form = new FormSpec(new RowAct("set", Say("work.setting.act.set"), false), "value", label, 0, "value", Say("work.setting.cast.label"), Initial: held is null ? null : $"{id}/{held.Agent}/{held.Account}");
        yield return Made(new Row(id, "setting", 0, new Text(label, null), HolderSaid(held, offers), RowState.Idle, null, null, null,
            held is null ? [] : [new RowAct("clear", Say("work.setting.act.clear"), false)], read, [.. offers.Select(o => $"{id}/{o.Agent}/{o.Account}")], Shape.Setting, Roles, null, form, held is null ? null : "cast"));
    }

    /// <summary>Who holds a role at the machine, in the reader's words: the agent, and its account by the name the owner gave it (never its id), or any account.</summary>
    static Text HolderSaid(Holder? held, IReadOnlyList<CastOffer> offers) => held switch
    {
        null => Text.Of("work.setting.cast.vacant"),
        { Account: "any" } => Text.Of("work.setting.cast.holder.any", new Dictionary<string, string> { ["agent"] = held.Agent }),
        _ => offers.FirstOrDefault(o => o.Agent == held.Agent && o.Account == held.Account)?.Name is { } name
            ? Text.Of("work.setting.cast.holder", new Dictionary<string, string> { ["agent"] = held.Agent, ["account"] = name })
            : Text.Of("work.setting.cast.holder.gone", new Dictionary<string, string> { ["agent"] = held.Agent }),
    };

    /// <summary>The pick of an agent and account for a role at the machine, written to its row (its mode and, with the same agent, its model and effort kept), or *Clear* removing the row.</summary>
    Words? Cast(Row row, Press press)
    {
        if (press.By is not { Kind: ActorKind.Owner }) return Say(WorkWords.RefusedChannel);
        var role = row.Id[$"cast/{Machine}/".Length..];
        Casted? next = null;
        if (press.Verb == "set")
        {
            if (machine!.Offers().FirstOrDefault(o => Field(press) == $"{row.Id}/{o.Agent}/{o.Account}") is not { } pick) return Say(WorkWords.RefusedField);
            var h = casting.Read().Rows.FirstOrDefault(r => r.Role == role && r.Place == Machine);
            var same = h?.Agent == pick.Agent;
            next = new Casted(pick.Agent, pick.Account, same ? h!.Model : null, same ? h!.Effort : null, h?.Mode ?? "own");
        }
        return casting.Write(Machine, [(role, next)]) ? null : Say("work.setting.refused.unreadable");
    }

    /// <summary>The harness mode of a casting row whose holder runs in one (the builder's, or a role cast at the machine outside set-up), its role and place in the reader's words, its holder the detail.</summary>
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
        try { return row.Id == ProposalId || row.Kind == "rule" ? await Settle(row, press, ct) : row.Id.StartsWith("risk/", StringComparison.Ordinal) ? Propose(row, press) : row.Id.StartsWith("mode/", StringComparison.Ordinal) ? Mode(row, press) : row.Id.StartsWith("cast/", StringComparison.Ordinal) && row.Kind == "setting" ? Cast(row, press) : Number(row, press); }
        catch (WorkRefusedException e) { return e.Reason; }
    }

    /// <summary>A press on an act's class, or on the files its row with paths names: the owner's picks (the standing proposal's, with these replaced) laid over the record as it
    /// stands and proposed to the policy, which keeps them in its log. Picks that leave the record as it is are no proposal. The files are a line each; a row is the same row
    /// by its kind, place and files, so new files are the old row cleared and a new one set (an owner row where there was none), and none typed removes it.</summary>
    Words? Propose(Row row, Press press)
    {
        var kind = row.Id["risk/".Length..].Split('/')[0];
        var (files, onPaths) = (row.Id.EndsWith("/paths/files", StringComparison.Ordinal), row.Id.EndsWith("/paths", StringComparison.Ordinal));
        var (_, record, _, readable) = policy.Standing();
        if (!readable) return Say(WorkWords.RefusedRow);
        string? option = null;
        if (press.Verb == "set" && !files)
        {
            var prefix = row.Id + "/";
            if (Field(press) is not { } picked || !picked.StartsWith(prefix, StringComparison.Ordinal) || !Offered().Contains(picked[prefix.Length..])) return Say(WorkWords.RefusedField);
            option = picked[prefix.Length..];
        }
        var typed = files ? Field(press, WorkRows.PatternField)?.Split('\n') : null;
        if (files && typed is null) return Say(WorkWords.RefusedField);
        var cleaned = Policy.Clean(typed);
        var open = policy.Open();
        var applied = Policy.Apply(record, open?.Picks ?? []);
        var named = PathRow(applied, kind);
        if (onPaths && named is null) return Say(WorkWords.RefusedRow);
        var made = new List<RiskPick>();
        if (files)
        {
            if (named is not null) made.Add(new RiskPick(kind, Machine, null, named.Paths));
            if (cleaned is not null) made.Add(new RiskPick(kind, Machine, (named ?? new RiskRow(kind, Machine, "owner", null)) with { Paths = cleaned }, cleaned));
        }
        else
        {
            var paths = onPaths ? named!.Paths : null;
            made.Add(new RiskPick(kind, Machine, option is null ? null : Wanted(kind, option)! with { Paths = paths }, paths));
        }
        var picks = (open?.Picks ?? []).Where(p => !made.Any(m => m.Is(p.Kind, p.Place, p.Paths))).Concat(made).ToList();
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
