using Pipe = System.Threading.Channels.Channel;
using Pipes = System.Threading.Channels;
using Daoris.Kernel.Rows;

namespace Daoris.Work;

/// <summary>One kind of this unit's rows. Rows are built from the ledger's folds; a change reaches watchers when the unit calls
/// <see cref="Refresh"/> after a write. A row the build no longer holds (a holder whose question is answered) is removed; no row offers an act in this slice.</summary>
sealed class WorkRows(string kind, Func<IReadOnlyList<Row>> build, Func<Row, Press, CancellationToken, Task<Words?>>? act = null) : IRowSource
{
    readonly object gate = new();
    readonly List<Pipes.Channel<RowChange>> watchers = [];
    readonly Dictionary<string, Row> known = [];

    public string Kind => kind;

    public async IAsyncEnumerable<RowChange> Watch([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        var channel = Pipe.CreateUnbounded<RowChange>();
        List<Row> snapshot;
        lock (gate)
        {
            Refresh();
            snapshot = [.. known.Values];
            watchers.Add(channel);
        }
        try
        {
            foreach (var row in snapshot) yield return new Upserted(row);
            await foreach (var change in channel.Reader.ReadAllAsync(ct)) yield return change;
        }
        finally { lock (gate) watchers.Remove(channel); }
    }

    public async Task<Answer> PressAsync(Press press, CancellationToken ct)
    {
        Row? row;
        lock (gate) { Refresh(); known.TryGetValue(press.RowId, out row); }
        if (row is null) return new Answer(null, WorkWords.Say(WorkWords.RefusedRow));
        if (press.Version is { } seen && seen != row.Version) return new Answer(null, WorkWords.Say(WorkWords.RefusedVersion));
        if (act is null || !row.Offers(press.Verb)) return new Answer(null, WorkWords.Say(WorkWords.RefusedVerb));
        if (await act(row, press, ct) is { } refusal) return new Answer(null, refusal);
        lock (gate) { Refresh(); return new Answer(known.GetValueOrDefault(press.RowId) ?? row, null); }   // a row the press settled may be gone: it is answered as it was pressed
    }

    public void Refresh()
    {
        lock (gate)
        {
            var built = build();
            foreach (var row in built)
            {
                if (known.TryGetValue(row.Id, out var last) && last.Version >= row.Version) continue;
                known[row.Id] = row;
                foreach (var watcher in watchers) watcher.Writer.TryWrite(new Upserted(row));
            }
            foreach (var gone in known.Keys.Except(built.Select(b => b.Id)).ToList())
            {
                var version = known[gone].Version + 1;
                known.Remove(gone);
                foreach (var watcher in watchers) watcher.Writer.TryWrite(new Removed(gone, version));
            }
        }
    }

    /// <summary>The holder of a role a question stands at is an actor of the line the question is about, for as long as it stands: its role, the agent and account it is cast to,
    /// and since when. The row goes with the answer.</summary>
    public static IReadOnlyList<Row> HolderRows(IReadOnlyList<QuestionState> questions, DateTimeOffset now) =>
        questions.Where(q => q.Answer is null && q.Held == "role" && q.Holder is not null).Select(q =>
            new Row($"holder/{q.Id}", "holder", q.Version, Text.Written(q.Holder!.Role),
                Text.Of(WorkWords.HolderOn, new Dictionary<string, string> { ["agent"] = q.Holder.Agent, ["account"] = q.Holder.Account }), RowState.Working, null, q.Since, q.Asked.Deadline, [],
                new Evidence("read", q.Since, q.Holder.Model), [], Shape.Agent, q.Asked.Subject)).ToList();

    public static IReadOnlyList<Row> AskRows(IReadOnlyList<AskState> asks, IReadOnlyList<QuestState> quests, DateTimeOffset now) =>
        asks.Select(a =>
        {
            var mine = quests.Where(q => q.Ask == a.Id).ToList();
            var closed = mine.Count(q => q.Phase is Phase.Done or Phase.Declined);
            var state = mine.Count == 0 ? RowState.Waiting :   // the intake is still routing it
                closed == mine.Count ? RowState.Done : RowState.Working;
            var detail = Text.Of(WorkWords.AskProgress, new Dictionary<string, string> { ["done"] = closed.ToString(), ["total"] = mine.Count.ToString() });
            return new Row($"ask/{a.Id}", "ask", a.Version, Text.Written(a.Words), detail, state, null, null, null, [],
                new Evidence("read", now, null), [.. mine.Select(q => $"quest/{q.Id}")]) with { Since = a.Since };
        }).ToList();

    static readonly IReadOnlyList<Kernel.Rows.Act> YesNo = [new Kernel.Rows.Act("yes", WorkWords.Say(WorkWords.ActYes), true), new Kernel.Rows.Act("no", WorkWords.Say(WorkWords.ActNo), true)];

    /// <summary>One wait is one row: the holder's (Waiting), the owner's or the final exit's (NeedsYou, with yes and no), then Done or
    /// Failed by how it ended.</summary>
    public static IReadOnlyList<Row> QuestionRows(IReadOnlyList<QuestionState> questions, DateTimeOffset now, Func<string?, Words> who) =>
        questions.SelectMany(q =>
        {
            var a = q.Asked;
            static Dictionary<string, string> args(params (string, string)[] pairs) => pairs.ToDictionary(p => p.Item1, p => p.Item2);
            Text detail = q.Answer is { } done
                ? new Text(new Words(WorkWords.AnswerDetail, args(("outcome", done.Outcome.ToString()), ("words", done.Words)), new Dictionary<string, Words> { ["by"] = who(done.By) }), null)
                : q.Taken ? Text.Of(WorkWords.WithdrawnDetail)
                : q.Held == "exit"
                    ? Text.Of(WorkWords.ExitDetail, args(("what", a.What), ("since", q.Since.ToString("u")), ("tried", string.Join("; ", q.Tried))))
                    : q.Held == "vacant"
                    ? Text.Of(WorkWords.VacantDetail, args(("what", a.What), ("tried", string.Join("; ", q.Tried)), ("until", q.VacantUntil?.ToString("u") ?? "")))
                    : new Text(new Words(WorkWords.QuestionDetail, args(("ifYes", a.IfYes), ("ifNo", a.IfNo), ("where", a.WhereToLook), ("how", a.HowKnown), ("model", a.Model)),
                        new Dictionary<string, Words> { ["asker"] = who(a.AskerActor) }), null);
            var state = q.Answer is { } ended ? ended.Outcome is Kernel.Outcome.Pass or Kernel.Outcome.Refused ? RowState.Done : RowState.Failed
                : q.Taken ? RowState.Off : q.Held is "role" or "vacant" ? RowState.Waiting : RowState.NeedsYou;
            var open = q is { Answer: null, Taken: false };
            var waits = !open ? null : q.Held == "role"
                ? Text.Of(WorkWords.WaitsHolder, args(("role", q.Holder!.Role)))
                : q.Held == "vacant" ? Text.Of(WorkWords.WaitsVacant, args(("role", a.Role ?? ""), ("until", q.VacantUntil?.ToString("u") ?? "")))
                : Text.Of(WorkWords.WaitsOwner);
            // What Daoris put to the holder is folded aside, a row of its own that the card opens on a press; the card says what was asked and what came back.
            var prompt = q.Prompt is null ? null : $"prompt/{q.Id}";
            var card = new Row($"question/{q.Id}", "question", q.Version, Text.Written(a.What), detail, state, waits, q.Since, a.Deadline,
                open && q.Held is "owner" or "exit" ? YesNo : [], new Evidence("said", q.Since, q.Answer?.Tier), prompt is null ? [] : [prompt], Shape.Card, a.Subject);
            return prompt is null ? new[] { card } : new[] { card, new Row(prompt, "prompt", q.Version, Text.Of(WorkWords.PromptTitle), Text.Written(q.Prompt!), RowState.Idle, null, q.Since, null, [], new Evidence("said", q.Since, null), [], Shape.Well, a.Subject) };
        }).ToList();

    /// <summary>The short commit of a witness, which the ledger keeps as `line@tip`.</summary>
    static string Tip(string? witness)
    {
        var all = witness ?? "";
        var tip = all[(all.LastIndexOf('@') + 1)..];
        return tip[..Math.Min(7, tip.Length)];
    }

    static RowState StateOf(Phase phase) => phase switch { Phase.Open => RowState.Waiting, Phase.Taken => RowState.Working, Phase.Done => RowState.Done, _ => RowState.Off };

    /// <summary>Each requirement of an ask (kind "need", about the ask) with, under it, a proof row for each quest of the ask (about the quest, its Class the repository): landed
    /// as a commit, which is code's measure, or not yet. The requirement is met when every quest landed, failed when all closed and one did not, and working until then.</summary>
    public static IReadOnlyList<Row> NeedRows(IReadOnlyList<AskState> asks, IReadOnlyList<QuestState> quests, DateTimeOffset now) =>
        asks.SelectMany(a =>
        {
            var mine = quests.Where(q => q.Ask == a.Id).ToList();   // the ledger lists the quests as they were published
            var state = mine.Count == 0 ? RowState.Waiting : mine.All(q => q.Phase == Phase.Done) ? RowState.Done : mine.All(q => q.Phase is Phase.Done or Phase.Declined) ? RowState.Failed : RowState.Working;
            var known = new Evidence("read", mine.Count == 0 ? now : mine.Max(q => q.Since), null);   // read from the ledger: nothing checks what a requirement should show
            return a.Requirements.SelectMany((r, i) =>
            {
                var proofs = mine.Select(q => new Row($"proof/{a.Id}/{i}/{q.Id}", "proof", q.Version, Text.Written(q.Title),
                    q.Phase == Phase.Declined ? Text.Written(q.Reason!) : q.Phase == Phase.Done ? Text.Of(WorkWords.ProofLanded, new Dictionary<string, string> { ["commit"] = Tip(q.Witness) }) : Text.Of(WorkWords.ProofOpen),
                    StateOf(q.Phase), null, q.Since, null, [], new Evidence(q.Phase == Phase.Done ? "measured" : "read", q.Since, null), [], Shape.Line, q.Id, Class: q.Repo)).ToList();
                var need = new Row($"need/{a.Id}/{i}", "need", a.Version, Text.Written(r.Words), Described(r, state), state, null, null, null, [], known, [.. proofs.Select(p => p.Id)], Shape.Need, a.Id);
                return proofs.Prepend(need);
            });
        }).ToList();

    /// <summary>What a requirement says under its words: what it should show, as the owner put it, until every quest landed; then that they did, with what it should show, which no one has checked.</summary>
    static Text? Described(Requirement r, RowState state) =>
        state != RowState.Done ? (r.Shows is null ? null : Text.Written(r.Shows))
        : r.Shows is null ? Text.Of(WorkWords.NeedLandedBare) : Text.Of(WorkWords.NeedLanded, new Dictionary<string, string> { ["shows"] = r.Shows });

    public static IReadOnlyList<Row> QuestRows(IReadOnlyList<QuestState> quests, DateTimeOffset now) =>
        quests.Select(q => new Row($"quest/{q.Id}", "quest", q.Version, Text.Written(q.Title),
            Text.Written(q.Phase == Phase.Declined ? q.Reason! : q.Brief), StateOf(q.Phase),
            q.Phase == Phase.Open ? Text.Of(WorkWords.WaitsTaker) : null, q.Since, null, [], new Evidence("read", q.Since, null), [], Class: q.Repo)).ToList();
}
