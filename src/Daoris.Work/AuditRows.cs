using System.Globalization;
using Daoris.Access;
using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Work;

/// <summary>The audit (kind `decided`): one entry a decision the gate wrote (an ask, a refusal, a held act) or a rule made, changed or removed, the newest <see cref="Shown"/>, newest first (the page's order is `Since`), and one line counting what is not shown. A plain allowed
/// command is none (its rule counts it). An ask's outcome is joined from its question by the verdict's subject (the question's asker); a decision names its rule (the one its answer made, else the one that decided), which stands in Settings, and its session, which stands on its page.
/// A line draws no state word (class `quiet`): its outcome says what happened. It offers no act. Its title is the first line of what was asked, cut (a session title's bound), and its well holds that whole up to a card's bound.
/// The rows are built again off the thread that asks (<see cref="Poke"/>): a decision never waits for the ledger to be read. The whole of both logs is read each time: they grow by decisions and rule writes, not by allowed commands, and asks that arrive meanwhile are one read.</summary>
sealed class AuditRows(Gate policy, TimeProvider clock, Func<string?, Words> who, Func<string, string?> titleOf, Func<IReadOnlyList<QuestionState>> questions, Func<string?, bool> isRoot)
{
    /// <summary>How many lines the page holds; the rest are counted.</summary>
    public const int Shown = 100;

    public const string Earlier = "audit/earlier";

    WorkRows? rows;
    int poked;

    public WorkRows Source => rows ??= new("decided", Build);

    /// <summary>Asks for the rows to be built again off the caller's thread, as a copy's rows are; asks that arrive meanwhile are one.</summary>
    public void Poke()
    {
        if (Interlocked.Exchange(ref poked, 1) == 1) return;
        _ = Task.Run(async () =>
        {
            Interlocked.Exchange(ref poked, 0);
            if (Building is { } building) await building();
            Source.Refresh();
        });
    }

    /// <summary>A test's seam: told as a build starts, on the thread that builds.</summary>
    internal Func<Task>? Building { get; set; }

    IReadOnlyList<Row> Build()
    {
        var asked = new Dictionary<string, QuestionState>();
        foreach (var q in questions()) asked.TryAdd(q.Asked.Asker, q);   // the first question of an asker, as a scan would find it
        var (lines, total) = policy.Audit(Shown);
        var read = new Evidence("read", lines.Count > 0 ? lines.Max(l => l.At) : clock.GetUtcNow(), null);   // as of the newest decision shown: a build that changes nothing re-sends nothing
        var rules = policy.Standing().Rules.ToDictionary(r => Gate.Key(r).Replace('\n', ' '), Gate.IdOf);
        var built = new List<Row> { new("audit/note", "audit-note", 1, Text.Of("work.audit.note"), null, RowState.Idle, null, null, null, [], read, [], Shape.Fact, "audit") };
        foreach (var line in lines) built.AddRange(line.Verdict is { } v ? Decided(line, v, rules, asked) : Written(line, rules));
        if (total > lines.Count)
            built.Add(new Row(Earlier, "audit-earlier", 1, Text.Of("work.audit.earlier", new Dictionary<string, string> { ["count"] = (total - lines.Count).ToString(CultureInfo.InvariantCulture) }), null, RowState.Idle, null, null, null, [], read, [], Shape.Fact, "audit"));
        return built;
    }

    Row Line(Gate.Audited line, Text title, Text? detail, RowState state, Words? says, string? opens, List<Row> children) =>
        new($"audit/{line.Id}", "decided", 1, title, detail, state, says is null ? null : new Text(says, null), line.At, null, [], new Evidence("read", line.At, null), [.. children.Select(c => c.Id)], Shape.Entry, "audit", opens, null, "fold quiet");   // a decision is no session that stopped: its outcome says what happened, no state word

    static Words Say(string key, params (string, Words)[] parts) => new(key, null, parts.ToDictionary(p => p.Item1, p => p.Item2));

    IEnumerable<Row> Decided(Gate.Audited line, Decided v, Dictionary<string, string> rules, Dictionary<string, QuestionState> asked)
    {
        var question = v.Subject is { } subject ? asked.GetValueOrDefault(subject) : null;
        var what = question?.Asked.Evidence ?? (v.Paths is { Count: > 0 } paths ? string.Join('\n', paths) : null);
        var children = new List<Row>();
        if (what is not null) children.Add(new Row($"audit/{line.Id}/what", "well", 1, Text.Written(Question.Cut(what)), Text.Of("work.audit.what"), RowState.Idle, null, line.At, null, [], new Evidence("read", line.At, null), [], Shape.Well, "audit"));   // a line's parts are as of its decision
        var made = question?.Answer?.Rule;   // the rule the answer made (From now on, Never) is the one the person meets afterwards; else the rule that decided
        if (made is not null ? rules.ContainsValue(made) : v.Rule is { } key && rules.TryGetValue(key, out made)) children.Add(Link(line, made!));
        var (state, says) = v.Effect switch
        {
            Effect.Allow => (RowState.Done, new Words("work.audit.allowed")),
            Effect.Deny => (RowState.Stopped, new Words("work.audit.denied")),
            _ => question?.Answer is { } done
                ? (done.Outcome == Outcome.Pass ? RowState.Done : RowState.Stopped, isRoot(done.By)
                    ? new Words(done.Outcome == Outcome.Pass ? done.Rule is null ? "work.audit.yes" : "work.audit.always" : done.Rule is null ? "work.audit.no" : "work.audit.never")
                    : Say("work.audit.role", ("role", who(done.By)), ("outcome", done.Outcome.Worded())))
                : question is null ? (RowState.Idle, null) : (RowState.NeedsYou, new Words("work.audit.open")),
        };
        var title = what is null ? Text.Of("work.kind." + v.Act) : Text.Written(Ledger.TitleOf(question?.Asked.Evidence ?? string.Join(' ', v.Paths!)));   // a command's first line, else the paths on one line, cut as a session's title is
        var session = v.Session is { } s ? titleOf(s) : null;
        var detail = new Text(new Words(session is null ? "work.audit.bare" : "work.audit.who", session is null ? null : new Dictionary<string, string> { ["session"] = session },
            new Dictionary<string, Words> { ["role"] = v.Role is null ? who(v.Actor) : Wording.Role(v.Role), ["place"] = Wording.Place(v.Place) }), null);
        return children.Prepend(Line(line, title, detail, state, says, v.Session is null ? null : $"session/{v.Session}", children));
    }

    IEnumerable<Row> Written(Gate.Audited line, Dictionary<string, string> rules)
    {
        var rule = line.Rule!;
        var title = new Text(WorkRows.RuleWords(Policy.Wire(rule), rule.Role, rule.Place, null, rule.Pattern), null);
        var children = rules.ContainsValue(Gate.IdOf(rule)) ? new List<Row> { Link(line, Gate.IdOf(rule)) } : [];   // a rule removed since is linked to nowhere
        return children.Prepend(Line(line, title, line.By is null ? null : new Text(who(line.By), null), RowState.Done, new Words("work.audit." + line.Type["rule.".Length..]), null, children));
    }

    /// <summary>*See the rule*: the rule an answer made, decided or was written, a line that opens Permissions at it where it still stands.</summary>
    Row Link(Gate.Audited line, string rule) => new($"audit/{line.Id}/rule", "fact", 1, Text.Of(Wording.SeeRule), null, RowState.Idle, null, line.At, null, [], new Evidence("read", line.At, null), [], Shape.Fact, rule, "settings/risk");
}
