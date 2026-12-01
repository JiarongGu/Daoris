using Pipe = System.Threading.Channels.Channel;
using Pipes = System.Threading.Channels;
using Daoris.Kernel;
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
    /// Failed by how it ended. The bus's requests it opened stand under it, after what was put to the holder; a wait at a holder is its open request's to say.
    /// An agent's ask to a role (<paramref name="talk"/> says its asker is a line's agent) is agents' talk: one folded line, the asker, who answered and the
    /// outcome, opening to what was put to the holder, its requests and the answer; one nobody could answer is the owner's card.</summary>
    public static IReadOnlyList<Row> QuestionRows(IReadOnlyList<QuestionState> questions, DateTimeOffset now, Func<string?, Words> who, Func<string?, bool> own, Func<string?, bool> talk) =>
        questions.SelectMany(q =>
        {
            var a = q.Asked;
            static Dictionary<string, string> args(params (string, string)[] pairs) => pairs.ToDictionary(p => p.Item1, p => p.Item2);
            Text detail = q.Answer is { } done
                ? Ended(WorkWords.AnswerDetail, WorkWords.AnswerDetailBare, done.Outcome, done.Words, done.By, who, own)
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
            var waits = !open || q.Held == "role" ? null : q.Held == "vacant" ? Text.Of(WorkWords.WaitsVacant, args(("role", a.Role ?? ""), ("until", q.VacantUntil?.ToString("u") ?? "")))
                : Text.Of(WorkWords.WaitsOwner);
            // What Daoris put to the holder is folded aside, a row of its own that the card opens on a press; the card says what was asked and what came back.
            var prompt = q.Prompt is null ? null : $"prompt/{q.Id}";
            var talking = a is { Role: not null, ToOwner: false, ActKind: null } && q.Held != "exit" && talk(a.AskerActor);   // at its exit it is the owner's decision card
            var said = talking && q.Answer is { } told ? new Row($"answer/{q.Id}", "answer", q.Version, Text.Written(told.Words), detail, state, null, q.Since, null, [], new Evidence("said", q.Since, told.Tier), [], Shape.Line, a.Subject) : null;
            var parts = new Dictionary<string, Words> { ["asker"] = who(a.AskerActor), ["holder"] = q.Answer is { } by ? who(by.By) : q.Holder is { } h ? Kernel.Actors.Worded(ActorKind.Agent, h.Role, null, h.Agent) : Kernel.Actors.Worded(ActorKind.Agent, a.Role) };
            if (q.Answer is { } o) parts["outcome"] = o.Outcome.Worded();
            var title = talking ? new Text(new Words(q.Answer is null ? WorkWords.TalkAsking : WorkWords.TalkAsk, null, parts), null) : Text.Written(a.What);
            var card = new Row($"question/{q.Id}", "question", q.Version, title, talking ? null : detail, state, waits, q.Since, a.Deadline, open && q.Held is "owner" or "exit" ? YesNo : [],
                new Evidence("said", q.Since, q.Answer?.Tier), [.. new[] { prompt }.Concat((q.Requests ?? []).Select(r => $"request/{r}")).Append(said?.Id).OfType<string>()], talking ? Shape.Fold : Shape.Card, a.Subject);
            var rows = new List<Row> { card };
            if (prompt is not null) rows.Add(new Row(prompt, "prompt", q.Version, Text.Of(WorkWords.PromptTitle), Text.Written(q.Prompt!), RowState.Idle, null, q.Since, null, [], new Evidence("said", q.Since, null), [], Shape.Well, a.Subject));
            if (said is not null) rows.Add(said);
            return rows;
        }).ToList();

    /// <summary>How an answer or a request ended: the outcome and who ended it, as catalogue words, and the words it was ended with only where they are that actor's
    /// own (<paramref name="own"/>: an agent's or a plugin's); the owner's press and a unit's job say it by the outcome alone, so no English of Daoris's shows.</summary>
    static Text Ended(string key, string bare, Kernel.Outcome outcome, string words, string by, Func<string?, Words> who, Func<string?, bool> own) =>
        new(new Words(own(by) ? key : bare, own(by) ? new Dictionary<string, string> { ["words"] = words } : null, new Dictionary<string, Words> { ["outcome"] = outcome.Worded(), ["by"] = who(by) }), null);

    /// <summary>How many of a line's ended requests stay rows, the newest; its open ones always do.</summary>
    const int EndedKept = 5;

    /// <summary>Each request the bus opened for a question (kind `request`, about the question's line or run, under its question's row), read from the bus, never re-derived:
    /// whom it asked; while open, who answers, then who is next (<paramref name="next"/>, else the owner) and until when; once ended, the outcome and who ended it. A line's
    /// open requests and its newest ended ones are rows; the rail's Calls card and the line's story show them.</summary>
    public static IReadOnlyList<Row> RequestRows(IReadOnlyList<QuestionState> questions, Func<string, RequestState?> request, Func<string?, Words> who, Func<string?, bool> own, Func<QuestionState, Words?> next) =>
        [.. questions.SelectMany(q => (q.Requests ?? []).Select(request).OfType<RequestState>().Select(r => (Q: q, R: r))).GroupBy(x => x.Q.Asked.Subject)
            .SelectMany(line => line.Where(x => x.R.End is null).Concat(line.Where(x => x.R.End is not null).OrderByDescending(x => x.R.End!.At).Take(EndedKept))).Select(x =>
        {
            var (q, r) = x;
            var role = r.Asked.Answerer.StartsWith("role:", StringComparison.Ordinal) ? r.Asked.Answerer["role:".Length..].Split('@')[0] : null;
            var asked = Kernel.Actors.Worded(ActorKind.Agent, role);
            var answers = q.Request == r.Id && q.Holder is { } h ? Kernel.Actors.Worded(ActorKind.Agent, h.Role, null, h.Agent) : asked;
            Text? waits = r.End is null ? new Text(new Words(WorkWords.WaitsRequest, null, new Dictionary<string, Words> { ["who"] = answers, ["next"] = next(q) ?? Kernel.Actors.Worded(ActorKind.Owner) }), null) : null;
            Text? ended = r.End is { } end ? Ended(WorkWords.RequestEnded, WorkWords.RequestEndedBare, end.Outcome, end.Words, end.By, who, own) : null;
            var state = r.End?.Outcome switch { null => RowState.Waiting, Kernel.Outcome.Pass or Kernel.Outcome.Red => RowState.Done, Kernel.Outcome.Refused => RowState.Off, _ => RowState.Failed };
            return new Row($"request/{r.Id}", "request", q.Version * 2 + (r.End is null ? 0 : 1), new Text(new Words(WorkWords.RequestTitle, null, new Dictionary<string, Words> { ["who"] = asked }), null),
                ended, state, waits, r.Opened, r.End is null ? r.Asked.Deadline : null, [], new Evidence("read", r.End?.At ?? r.Opened, r.End?.Tier), [], Shape.Line, q.Asked.Subject);   // its end alone raises its version
        })];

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
