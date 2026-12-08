using System.Globalization;
using Daoris.Access;
using System.Text.Json;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using RowAct = Daoris.Kernel.Rows.RowAction;

namespace Daoris.Work;

/// <summary>The settings this unit owns, as rows the window draws and presses (kind `setting`): one row per Daoris act (`policy/&lt;act&gt;`, its effect at the machine as the pick, the
/// rule that decides it as the detail) and the casting's two numbers (`times/vacancyHours`, `times/turnMinutes`, each with its source and *Clear*). A press on an act's row
/// writes or replaces the machine rule of that act without paths (*Clear* removes it, and the starting rule applies again), and a landing's files are a rule of their own; root's press
/// writes at once, and the policy checks the channel of every write (D394). The rules stand in one list (`rule/&lt;hash&gt;`), each its action (a harness pattern in a field root
/// saves), its effect and place, who made it and when, its uses and a held *Remove*. Each builder's casting row offers its harness mode (`mode/&lt;place&gt;/builder`: own, full or ask), the
/// pick written to that row. Nothing here evaluates an act but to say which rule decides it.</summary>
sealed class SettingRows
{
    const string Machine = "machine", Answering = "answer:", Roles = "roles";

    readonly Gate policy;
    readonly Casting casting;
    readonly Evidence read;
    readonly (IReadOnlyList<string> Roles, Func<IReadOnlyList<(string Agent, string Account, string? Name)>> Offers)? machine;
    readonly Func<string?, Words> who;
    readonly Func<string?, IReadOnlyList<string>> reviewers;
    readonly Func<string, string?> titleOf;
    readonly object gate = new();
    readonly Dictionary<string, (string Signature, long Version)> made = [];

    public SettingRows(Gate policy, Casting casting, TimeProvider clock, Func<string?, Words> who, Func<string?, IReadOnlyList<string>> reviewers, Func<string, string?> titleOf, (IReadOnlyList<string> Roles, Func<IReadOnlyList<(string Agent, string Account, string? Name)>> Offers)? machine = null)
    {
        this.machine = machine;
        this.policy = policy;
        this.casting = casting;
        this.who = who;
        this.reviewers = reviewers;
        this.titleOf = titleOf;
        read = new Evidence("read", clock.GetUtcNow(), null);
        Source = new WorkRows("setting", Build, Pressed);
    }

    public WorkRows Source { get; }

    public void Refresh() => Source.Refresh();

    static Words Say(string key, params (string Name, string Value)[] args) => WorkWords.Say(key, args);
    static Words Lacking => Say(WorkWords.RefusedPermission, ("act", Acts.Configure));

    /// <summary>An act's effect as its row says it (the window groups the rows by it): `none` for an allow, `role:&lt;reviewer&gt;` or `root`.</summary>
    static string Value(Effect effect, string? resolver) => effect switch { Effect.Allow => "none", Effect.Deny => Policy.Deny, _ => resolver == IReviews.Root ? Policy.Root : Policy.Reviewed + resolver };

    IReadOnlyList<Row> Build()
    {
        var rows = new List<Row>();
        var (_, rules, readable) = policy.Standing();
        if (!readable) rows.Add(Made(new Row("policy/unreadable", "setting", 0, Text.Of(WorkWords.Unreadable), Text.Of("work.setting.policy.unreadable.detail"), RowState.Failed, null, null, null, [], read, [], Shape.Item, "risk")));
        else
        {
            foreach (var kind in Gate.Actions) rows.AddRange(PolicyRows(kind, rules));
            rows.AddRange(RuleRows(rules));
        }
        foreach (var (name, fallback, _, _) in Casting.Numbers) rows.Add(NumberRow(name, fallback));
        if (casting.Read() is { Readable: true } table)
        {
            foreach (var role in machine?.Roles ?? []) rows.AddRange(CastRows(role, table.Rows.FirstOrDefault(r => r.Role == role && r.Place == Machine)));
            foreach (var holder in table.Rows.Where(r => r.Role == CastRoles.Builder || !(CastRoles.All.Contains(r.Role)))) rows.AddRange(ModeRows(holder));
        }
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

    /// <summary>The effect a pick names (`none`, `root`, `role:&lt;r&gt;`), none where it names no effect.</summary>
    static (Effect Effect, string? Resolver)? Wanted(string option) => option == "none" ? (Effect.Allow, null) : Policy.Unwire(option);

    /// <summary>The effects root may pick for an act, allow and root and each role but the panel, which answers a brainstorm, never an act.</summary>
    static List<string> Offered() => ["none", "root", "deny", .. CastRoles.All.Where(r => r != Panel.Role).Select(r => $"role:{r}")];

    /// <summary>The role an act's own row is the rule of: the builder's for a part (the starting rule names it), any role's for the rest.</summary>
    static string RowRole(string kind) => kind == Call.Part ? CastRoles.Builder : "*";

    static bool Own(Rule s, string kind) => s.Role == RowRole(kind) && s.Act == kind && s.Place == Machine && s.Paths is not { Count: > 0 };

    /// <summary>An act's effect at the machine, as its own entry: each effect a choice and the setting row naming the one that holds now and the rule that gave it (the star
    /// rule too). A landing, whose acts name the files they change, has a second entry for the files of its rule with files, a line a glob.</summary>
    IEnumerable<Row> PolicyRows(string kind, IReadOnlyList<Rule> rules)
    {
        var decision = policy.Explain(Call.Of(kind, Machine, "settings", kind == Call.Part ? CastRoles.Builder : null));
        foreach (var role in rules.Where(s => s.Role != "*" && s.Act != Call.Run).Select(s => s.Role).Distinct())   // the strictest any role meets: a rule of one role is no "none"
            if (policy.Explain(Call.Of(kind, Machine, "settings", role)) is var d && Gate.Strictness(d.Effect, d.Resolver) > Gate.Strictness(decision.Effect, decision.Resolver)) decision = d;
        var title = Text.Of(kind == Call.Part ? "work.setting.policy.builder.part" : $"work.kind.{kind}");   // the part's row is the builder's rule: her parts are governed by the rules for her role
        var source = decision.Rule is { } by
            ? new Text(new Words(by.Role == "*" ? WorkWords.PolicySource : WorkWords.PolicySource + ".role", new Dictionary<string, string> { ["kind"] = kind },
                new Dictionary<string, Words> { ["action"] = new($"work.kind.{by.Act}"), ["place"] = Wording.Place(by.Place), ["role"] = Wording.Role(by.Role) }), null)
            : Text.Of(WorkWords.PolicySourceNone, new Dictionary<string, string> { ["kind"] = kind });
        var (id, value, options) = ($"policy/{kind}", Value(decision.Effect, decision.Resolver), Offered());
        if (!options.Contains(value)) options.Add(value);   // what holds now (a role the policy names by hand) stays a choice
        foreach (var option in options)
            yield return Made(new Row($"{id}/{option}", "choice", 0, new Text(Option(option), null), null, RowState.Idle, null, null, null, [], read, [], Shape.Inline, "risk"));
        var form = new FormSpec(new RowAct("set", Say("work.setting.act.set"), false), "value", Say("work.setting.policy.field"), 0, "value", Say("work.setting.policy.pick"), Initial: $"{id}/{value}");
        yield return Made(new Row(id, "setting", 0, title, source, RowState.Idle, null, null, null,
            rules.Any(s => Own(s, kind)) ? [new RowAct("clear", Say("work.setting.act.clear"), false)] : [], read, [.. options.Select(o => $"{id}/{o}")], Shape.Setting, "risk", null, form, value));
        if (kind != Call.Land) yield break;
        var named = Landing(rules, kind);
        if (named is not null)   // the rule for some files, beside the act's own: the files it names and its effect
            yield return Made(new Row($"{id}/paths", "setting", 0, new Text(new Words("work.setting.policy.paths", new Dictionary<string, string> { ["paths"] = Words.List(named.Paths!) },
                new Dictionary<string, Words> { ["kind"] = new($"work.kind.{kind}") }), null), null, RowState.Idle, null, null, null, [], read, [], Shape.Setting, "risk", null, null,
                Value(named.Effect, named.Resolver)));
        var files = string.Join('\n', named?.Paths ?? []);
        yield return Made(new Row($"{id}/paths/files", "setting", 0, Text.Of("work.setting.policy.paths.field"), null, RowState.Idle, null, null, null, [], read, [], Shape.Setting, "risk", null,
            new FormSpec(new RowAct("set", Say("work.setting.act.set"), false), WorkRows.PatternField, Say("work.setting.policy.paths.field"), 3, Initial: files), files));
    }

    /// <summary>The machine rule that names files for an act (the first), where the policy has one.</summary>
    static Rule? Landing(IEnumerable<Rule> rules, string kind) => rules.FirstOrDefault(s => s.Role == "*" && s.Act == kind && s.Place == Machine && s.Paths is { Count: > 0 });

    /// <summary>The rules, one list: each labelled with its action and its effect for its principal at its place, as the card's always said it; who made it (Daoris's
    /// default for a starting one), its uses and the last, which is the row's time (the window draws it in the reader's own time); a harness rule's pattern in a field root's
    /// channel saves; the items of one menu setting each other effect (allowed, root, a role cast at its place); and a held *Remove*.</summary>
    IEnumerable<Row> RuleRows(IReadOnlyList<Rule> rules)
    {
        var cast = rules.Select(s => s.Place).Distinct().ToDictionary(p => p, p => reviewers(p));   // one casting read a place
        return rules.Select(s =>
        {
            var by = new Dictionary<string, Words> { ["by"] = s.By == Gate.Seeded ? new Words(WorkWords.RuleSeed) : who(s.By) };
            var detail = s.Until is { } until ? new Words(WorkWords.RuleUntil, null, by, new Dictionary<string, DateTimeOffset> { ["until"] = until })   // a rule with a lifetime says its end or its session
                : s.Session is { } session ? new Words(WorkWords.RuleSession, new Dictionary<string, string> { ["title"] = titleOf(session) ?? session }, by)
                : new Words(s.Used is null ? WorkWords.RuleUnused : WorkWords.RuleDetail, new Dictionary<string, string> { ["uses"] = s.Uses.ToString(CultureInfo.InvariantCulture) }, by, s.Used is { } last ? new Dictionary<string, DateTimeOffset> { ["last"] = last } : null);
            var current = Policy.Wire(s);
            var answers = new[] { Policy.Allow, Policy.Root, Policy.Deny }.Concat(cast[s.Place].Select(x => Policy.Reviewed + x)).Where(a => a != current && s.Until is null && s.Session is null)   // only an allow may end, and an ask or a deny cannot
                .Select(a => new RowAct(Answering + a, new Words(WorkWords.RuleAnswerAct, null, new Dictionary<string, Words> { ["answer"] = WorkRows.AnswerWords(a) }), true,
                    Menu: Say(WorkWords.RuleAnswerMenu)));
            var harness = s.Act == Call.Run;
            return Made(new Row(Gate.IdOf(s), "rule", 0, new Text(harness ? WorkRows.RuleWords(current, s.Role, s.Place, pattern: s.Pattern) : DaorisWords(s, current), null), new Text(detail, null),
                RowState.Idle, null, s.Made, s.Until, [.. answers, new RowAct("remove", Say(WorkWords.RuleRemove), true)], read, [], Shape.Entry, "risk",
                Form: harness && s.Until is null && s.Session is null ? WorkRows.PatternForm(new RowAct("set", Say(WorkWords.RuleSet), false), [s.Pattern!]) : null, Class: "fold quiet",
                Figures: new Dictionary<string, long> { ["made"] = s.Made.ToUnixTimeMilliseconds(), ["seed"] = s.By == Gate.Seeded ? 1 : 0, ["uses"] = s.Uses }));
        });
    }

    /// <summary>A Daoris act's rule in words: the act (any, for the starting rule), the files it names, its place and its effect.</summary>
    static Words DaorisWords(Rule s, string current)
    {
        var parts = new Dictionary<string, Words> { ["role"] = s.Role == "*" ? new Words(WorkWords.RuleAnyRole) : Wording.Role(s.Role), ["kind"] = new($"work.kind.{s.Act}"), ["scope"] = WorkRows.ScopeWords(WorkWords.RuleScope, s.Place, null), ["answer"] = WorkRows.AnswerWords(current) };
        return new(s.Paths is { Count: > 0 } files ? WorkWords.RuleOfPaths : WorkWords.RuleOf, s.Paths is null ? null : new Dictionary<string, string> { ["paths"] = Words.List(s.Paths) }, parts);
    }

    /// <summary>An act's effect in words: a role by the one wording of a role, never its id.</summary>
    static Words Option(string option) => option.StartsWith("role:", StringComparison.Ordinal)
        ? new Words("work.setting.option.role", null, new Dictionary<string, Words> { ["role"] = Wording.Role(option[5..]) }) : new Words($"work.setting.option.{option}");

    /// <summary>The form that casts a role at the machine outside set-up: its agent with one of its accounts, each pick a line, the holder now (or that none is) the detail; it names no role of its own.</summary>
    IEnumerable<Row> CastRows(string role, Seat? held)
    {
        var id = $"cast/{Machine}/{role}";
        var picks = machine!.Value.Offers();
        foreach (var o in picks)
            yield return Made(new Row($"{id}/{o.Agent}/{o.Account}", "choice", 0, o.Name is null ? Text.Of("work.setting.cast.any", new Dictionary<string, string> { ["agent"] = o.Agent }) : Text.Of("work.setting.cast.pick", new Dictionary<string, string> { ["agent"] = o.Agent, ["account"] = o.Name }),
                null, RowState.Idle, null, null, null, [], read, [], Shape.Inline, Roles));
        var label = new Words("work.setting.cast", null, new Dictionary<string, Words> { ["role"] = Wording.Role(role) });
        var form = new FormSpec(new RowAct("set", Say("work.setting.act.set"), false), "value", label, 0, "value", Say("work.setting.cast.label"), Initial: held is null ? null : $"{id}/{held.Agent}/{held.Account}");
        yield return Made(new Row(id, "setting", 0, new Text(label, null), HolderSaid(held, picks), RowState.Idle, null, null, null,
            held is null ? [] : [new RowAct("clear", Say("work.setting.act.clear"), false)], read, [.. picks.Select(o => $"{id}/{o.Agent}/{o.Account}")], Shape.Setting, Roles, null, form, held is null ? null : "cast"));
    }

    /// <summary>Who holds a role at the machine, in the reader's words: the agent, and its account by the name root gave it (never its id), or any account.</summary>
    static Text HolderSaid(Seat? held, IReadOnlyList<(string Agent, string Account, string? Name)> offers) => held switch
    {
        null => Text.Of("work.setting.cast.vacant"),
        { Account: "any" } => Text.Of("work.setting.cast.holder.any", new Dictionary<string, string> { ["agent"] = held.Agent }),
        _ => offers.Where(o => o.Agent == held.Agent && o.Account == held.Account).Select(o => o.Name).FirstOrDefault() is { } name
            ? Text.Of("work.setting.cast.holder", new Dictionary<string, string> { ["agent"] = held.Agent, ["account"] = name })
            : Text.Of("work.setting.cast.holder.gone", new Dictionary<string, string> { ["agent"] = held.Agent }),
    };

    /// <summary>The pick of an agent and account for a role at the machine, written to its row (its mode and, with the same agent, its model and effort kept), or *Clear* removing the row.</summary>
    Words? Cast(Row row, Press press)
    {
        var role = row.Id[$"cast/{Machine}/".Length..];
        Seat? next = null;
        if (press.Verb == "set")
        {
            var chosen = machine!.Value.Offers().Where(o => Field(press) == $"{row.Id}/{o.Agent}/{o.Account}").ToList();
            if (chosen is not [var pick]) return Say(WorkWords.RefusedField);
            var h = casting.Read().Rows.FirstOrDefault(r => r.Role == role && r.Place == Machine);
            var same = h?.Agent == pick.Agent;
            next = new Seat(role, Machine, pick.Agent, pick.Account, same ? h!.Model : null, same ? h!.Effort : null, h?.Mode ?? "own");
        }
        return casting.Write(Machine, next is null ? [] : [next], next is null ? [role] : []) ? null : Say("work.setting.refused.unreadable");
    }

    /// <summary>The harness mode of a casting row whose holder runs in one (the builder's, or a role cast at the machine outside set-up), its role and place in the reader's words, its holder the detail.</summary>
    IEnumerable<Row> ModeRows(Seat holder)
    {
        var id = $"mode/{holder.Place}/{holder.Role}";
        foreach (var mode in CastRoles.Modes)
            yield return Made(new Row($"{id}/{mode}", "choice", 0, Text.Of($"mode.{mode}"), null, RowState.Idle, null, null, null, [], read, [], Shape.Inline, Roles));
        var label = new Words("work.setting.mode", null, new Dictionary<string, Words> { ["role"] = Wording.Role(holder.Role), ["place"] = Wording.Place(holder.Place) });
        var form = new FormSpec(new RowAct("set", Say("work.setting.act.set"), false), "value", label, 0, "value", Say("work.setting.mode.pick"), Initial: $"{id}/{holder.Mode}");
        yield return Made(new Row(id, "setting", 0, new Text(label, null), Text.Of("work.setting.mode.holder", new Dictionary<string, string> { ["agent"] = holder.Agent }), RowState.Idle, null, null, null,
            [], read, [.. CastRoles.Modes.Select(m => $"{id}/{m}")], Shape.Setting, Roles, null, form, holder.Mode));
    }

    /// <summary>The pick of a builder row's mode, written to that row as it stands (own as no mode at all).</summary>
    Words? Mode(Row row, Press press, Actor by)
    {
        var (place, role) = (row.Id["mode/".Length..row.Id.LastIndexOf('/')], row.Id[(row.Id.LastIndexOf('/') + 1)..]);
        if (Field(press) is not { } picked || !picked.StartsWith(row.Id + "/", StringComparison.Ordinal) || !CastRoles.Modes.Contains(picked[(row.Id.Length + 1)..])) return Say(WorkWords.RefusedField);
        if (casting.Read().Rows.FirstOrDefault(r => r.Place == place && r.Role == role) is not { } h) return Say(WorkWords.RefusedRow);
        if ((h.Mode ?? "ask") == "ask" && picked[(row.Id.Length + 1)..] != "ask" && policy.WhyNot(by, new Rule(role, Call.Run, null, place, null, Effect.Allow, null, default, "")) is not null) return WorkWords.WiderWords(role);   // the gate would decide none of the role's commands: a loosening of `run`, which the bound decides
        return casting.Write(place, [h with { Mode = picked[(row.Id.Length + 1)..] }], []) ? null : Say("work.setting.refused.unreadable");
    }

    Row NumberRow(string name, double fallback)
    {
        var raw = casting.Setting(name) is { } r && Casting.Valid(name, r) ? r : (double?)null;
        var value = (raw ?? fallback).ToString(CultureInfo.InvariantCulture);
        var form = new FormSpec(new RowAct("set", Say("work.setting.act.set"), false), "value", Say($"work.setting.machine.{name}"), 1, Initial: value);
        return Made(new Row($"times/{name}", "setting", 0, Text.Of($"work.setting.machine.{name}"), Text.Of($"work.setting.source.{(raw is null ? "default" : "file")}"), RowState.Idle, null, null, null,
            raw is null ? [] : [new RowAct("clear", Say("work.setting.act.clear"), false)], read, [], Shape.Setting, "times", null, form, value));
    }

    static string? Field(Press press, string key = "value") =>
        press.Payload is { ValueKind: JsonValueKind.Object } p && p.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    async Task<Words?> Pressed(Row row, Press press, CancellationToken ct)
    {
        try
        {
            if (press.By is not { } by || !policy.Holds(by, Acts.Configure)) return Lacking;   // every setting, the machine's numbers too; the policy checks `grant` again at the write
            if (row.Id.StartsWith("mode/", StringComparison.Ordinal)) return Mode(row, press, by);
            if (row.Id.StartsWith("cast/", StringComparison.Ordinal) && row.Kind == "setting") return Cast(row, press);
            if (!row.Id.StartsWith("policy/", StringComparison.Ordinal) && row.Kind != "rule") return Number(row, press);
            return row.Kind == "rule" ? await Settle(row, press, by, ct) : await Pick(row, press, by, ct);
        }
        catch (WorkRefusedException e) { return e.Reason; }
        catch (AccessRefusedException e) { return Policy.Refused(e).Reason; }
    }

    /// <summary>A press on an act's effect, or on the files its rule names, written at once as root's. A pick replaces the machine rule of the act without files (*Clear*
    /// removes it, so the starting rule applies again). The files are a line each: new files replace the files of the rule that names some (a root rule where there was none),
    /// and none typed removes it.</summary>
    async Task<Words?> Pick(Row row, Press press, Actor by, CancellationToken ct)
    {
        var kind = row.Id["policy/".Length..].Split('/')[0];
        var (_, rules, readable) = policy.Standing();
        if (!readable) return Say(WorkWords.RefusedRow);
        if (row.Id.EndsWith("/paths/files", StringComparison.Ordinal))
        {
            var typed = Field(press, WorkRows.PatternField)?.Split('\n');
            if (typed is null) return Say(WorkWords.RefusedField);
            var (named, files) = (Landing(rules, kind), Gate.Clean(typed));
            if (files is null && named is not null) await policy.RemoveAsync(named.Role, named.Act, named.Pattern, named.Place, named.Paths, by, ct);
            else if (files is not null && named is null) await policy.SetAsync(new Rule("*", kind, null, Machine, files, Effect.Ask, IReviews.Root, default, ""), by, ct);
            else if (files is not null) await policy.ChangeAsync(named, s => s! with { Paths = files }, by, ct);
            return null;
        }
        if (press.Verb == "clear") { await policy.RemoveAsync(RowRole(kind), kind, null, Machine, null, by, ct); return null; }
        var prefix = row.Id + "/";
        if (Field(press) is not { } picked || !picked.StartsWith(prefix, StringComparison.Ordinal) || !Offered().Contains(picked[prefix.Length..]) || Wanted(picked[prefix.Length..]) is not { } wanted)
            return Say(WorkWords.RefusedField);
        await policy.SetAsync(new Rule(RowRole(kind), kind, null, Machine, null, wanted.Effect, wanted.Resolver, default, ""), by, ct);
        return null;
    }

    /// <summary>A rule's edit, its other effect or its held *Remove*, written at once as root's.</summary>
    async Task<Words?> Settle(Row row, Press press, Actor by, CancellationToken ct)
    {
        if (policy.Standing().Rules.FirstOrDefault(s => Gate.IdOf(s) == row.Id) is not { } rule) return Say(WorkWords.RefusedRow);
        var typed = press.Payload is { ValueKind: JsonValueKind.Object } p && p.TryGetProperty(WorkRows.PatternField, out var v) ? v.GetString()?.Trim() : null;
        var answer = press.Verb.StartsWith(Answering, StringComparison.Ordinal) ? Policy.Unwire(press.Verb[Answering.Length..]) : null;
        var pattern = press.Verb == "set" ? Policy.Checked(typed ?? "") : null;
        if (pattern is not null && rule.Act != Call.Run) return Say(WorkWords.RefusedField);   // a Daoris act is no pattern
        Func<Rule?, Rule?> change = press.Verb == "remove" ? _ => null   // each a change of the policy's own copy, its uses counted once
            : stored => stored! with { Pattern = pattern ?? stored.Pattern, Effect = answer?.Effect ?? stored.Effect, Resolver = answer is null ? stored.Resolver : answer.Value.Resolver, By = by.Id };
        await policy.ChangeAsync(rule, change, by, ct);
        return null;
    }

    Words? Number(Row row, Press press)
    {
        var name = row.Id["times/".Length..];
        double? value = null;
        if (press.Verb == "set")
        {
            if (!double.TryParse(Field(press)?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) || !Casting.Valid(name, number)) return Say("work.setting.refused.number");
            value = number;
        }
        return casting.WriteSetting(name, value) ? null : Say("work.setting.refused.unreadable");
    }
}
