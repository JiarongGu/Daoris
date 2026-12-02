using Pipe = System.Threading.Channels.Channel;
using Pipes = System.Threading.Channels;
using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Work;

/// <summary>One kind of this unit's rows. Rows are built from the ledger's folds; a change reaches watchers when the unit calls
/// <see cref="Refresh"/> after a write. A row the build no longer holds (a holder whose question is answered) is removed. A row is sent again whenever its
/// build's version rises or what it says changed (who is next after a holder changes with the casting alone), at a version above every one its id had (a
/// removal's included) and never below the one its build gives.</summary>
sealed class WorkRows(string kind, Func<IReadOnlyList<Row>> build, Func<Row, Press, CancellationToken, Task<Words?>>? act = null) : IRowSource
{
    readonly object gate = new();
    readonly List<Pipes.Channel<RowChange>> watchers = [];
    readonly Dictionary<string, (string Content, Row Row)> known = [];
    readonly Dictionary<string, long> high = [];

    public string Kind => kind;

    public async IAsyncEnumerable<RowChange> Watch([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        var channel = Pipe.CreateUnbounded<RowChange>();
        List<Row> snapshot;
        lock (gate)
        {
            Refresh();
            snapshot = [.. known.Values.Select(k => k.Row)];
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
        lock (gate) { Refresh(); row = known.TryGetValue(press.RowId, out var k) ? k.Row : null; }
        if (row is null) return new Answer(null, WorkWords.Say(WorkWords.RefusedRow));
        if (press.Version is { } seen && seen != row.Version) return new Answer(null, WorkWords.Say(WorkWords.RefusedVersion));
        if (act is null || !row.Offers(press.Verb)) return new Answer(null, WorkWords.Say(WorkWords.RefusedVerb));
        if (await act(row, press, ct) is { } refusal) return new Answer(null, refusal);
        lock (gate) { Refresh(); return new Answer(known.TryGetValue(press.RowId, out var now) ? now.Row : row, null); }   // a row the press settled may be gone: it is answered as it was pressed
    }

    public void Refresh()
    {
        lock (gate)
        {
            var built = build();
            foreach (var fresh in built)
            {
                var content = System.Text.Json.JsonSerializer.Serialize(fresh with { Version = 0 });
                if (known.TryGetValue(fresh.Id, out var last) && last.Content == content && last.Row.Version >= fresh.Version) continue;
                var row = fresh with { Version = Math.Max(fresh.Version, high.TryGetValue(fresh.Id, out var seen) ? seen + 1 : fresh.Version) };
                high[row.Id] = row.Version;
                known[row.Id] = (content, row);
                foreach (var watcher in watchers) watcher.Writer.TryWrite(new Upserted(row));
            }
            foreach (var gone in known.Keys.Except(built.Select(b => b.Id)).ToList())
            {
                high[gone] = known[gone].Row.Version + 1;
                known.Remove(gone);
                foreach (var watcher in watchers) watcher.Writer.TryWrite(new Removed(gone, high[gone]));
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

    /// <summary>How many of a subject's ended questions stay rows, the newest; its open ones always do.</summary>
    public const int EndedShown = 20;

    /// <summary>The figure on a subject's row that counts its ended questions no row shows.</summary>
    public const string QuestionsEarlier = "questions-earlier";

    /// <summary>The subject a question counts against: the first segment of what it is about, its line (with what the line's supervisor was asked `about` it),
    /// its run (with each candidate the run asked about) or its ask (with its pieces).</summary>
    public static string SubjectOf(QuestionState q) => q.Asked.Subject.Split('/')[0];

    /// <summary>The questions that stand as rows, so a home's rows do not grow with its life: each open one, and of each subject's (<see cref="SubjectOf"/>)
    /// answered or withdrawn ones the newest <see cref="EndedShown"/>, by their last fact; Earlier counts, by subject, those left out. The ended questions of a
    /// subject whose own row has left the window (<paramref name="gone"/>: a delivery run finished more than a day ago) leave with it and are counted nowhere.</summary>
    public static (IReadOnlyList<QuestionState> Shown, IReadOnlyDictionary<string, long> Earlier) Bounded(IReadOnlyList<QuestionState> questions, Func<string, bool>? gone = null)
    {
        var ended = questions.Where(q => q.Answer is not null || q.Taken).GroupBy(SubjectOf).Select(g => (Ended: g, Gone: gone?.Invoke(g.Key) == true)).ToList();
        var earlier = ended.Where(g => !g.Gone).SelectMany(g => g.Ended.OrderByDescending(q => q.Last).Skip(EndedShown)).ToList();
        var ids = ended.Where(g => g.Gone).SelectMany(g => g.Ended).Concat(earlier).Select(q => q.Id).ToHashSet();
        return ([.. questions.Where(q => !ids.Contains(q.Id))], earlier.GroupBy(SubjectOf).ToDictionary(g => g.Key, g => (long)g.Count()));
    }

    /// <summary>An ask with the quests it became, known as of the newest of it and them (never the moment it is read, so a row nothing changed is not sent
    /// again), counting the questions about it no row shows.</summary>
    public static IReadOnlyList<Row> AskRows(IReadOnlyList<AskState> asks, IReadOnlyList<QuestState> quests, IReadOnlyDictionary<string, long>? earlier = null) =>
        asks.Select(a =>
        {
            var mine = quests.Where(q => q.Ask == a.Id).ToList();
            var closed = mine.Count(q => q.Phase is Phase.Done or Phase.Declined);
            var state = mine.Count == 0 ? RowState.Waiting :   // the intake is still routing it
                closed == mine.Count ? RowState.Done : RowState.Working;
            var detail = Text.Of(WorkWords.AskProgress, new Dictionary<string, string> { ["done"] = closed.ToString(), ["total"] = mine.Count.ToString() });
            return new Row($"ask/{a.Id}", "ask", a.Version, Text.Written(a.Words), detail, state, null, null, null, [],
                new Evidence("read", mine.Select(q => q.Since).Append(a.Since).Max(), null), [.. mine.Select(q => $"quest/{q.Id}")]) with { Since = a.Since,
                Figures = earlier?.GetValueOrDefault(a.Id) is > 0 and var n ? new Dictionary<string, long> { [QuestionsEarlier] = n } : null };
        }).ToList();

    static readonly IReadOnlyList<Kernel.Rows.Act> YesNo = [new Kernel.Rows.Act("yes", WorkWords.Say(WorkWords.ActYes), true), new Kernel.Rows.Act("no", WorkWords.Say(WorkWords.ActNo), true)];

    /// <summary>The payload key of the pattern an owner's "always" keeps, and of a rule's edit in Settings.</summary>
    internal const string PatternField = "pattern";

    /// <summary>The owner's answers: yes and no; to a permission ask, yes once, then (where a rule may name it) the items of one menu, *Always…*: under each place a rule
    /// may hold for the asking role (its repository, its room where the place has one, everywhere), allowed or reviewed by each role cast at its place; then no. Its
    /// rule's pattern is the card's field, prefilled with the suggestion.</summary>
    static IReadOnlyList<Kernel.Rows.Act> Answers(Question a, Func<string?, IReadOnlyList<string>> reviewers) => a.ActKind != PermissionAct.Kind ? YesNo :
    [
        new("yes", WorkWords.Say(WorkWords.ActOnce), true),
        .. a.Suggestion is not { } s ? [] : Policy.Scopes(Casting.Normalize(a.Place)).SelectMany(scope => new string?[] { null }.Concat(reviewers(a.Place)).Select(role =>
            new Kernel.Rows.Act(Policy.Always + scope.Scope + (role is null ? "" : ":" + role),
                role is null ? WorkWords.Say(WorkWords.AlwaysAllow) : new Words(WorkWords.AlwaysReview, null, Said(("reviewer", Wording.Role(role)))), true,
                Tip: RuleWords(role is null ? Policy.Allow : Policy.Reviewed + role, s.Role, scope.Place, scope.Scope),
                Menu: WorkWords.Say(WorkWords.Always), Group: ScopeWords(WorkWords.AlwaysIn, scope.Place, scope.Scope)))),
        YesNo[1],
    ];

    /// <summary>A rule in words, as the card's always and Settings say it: its answer (allowed, reviewed by a role, asked of the owner) for its role in its scope, and in
    /// Settings its pattern first.</summary>
    internal static Words RuleWords(string answer, string role, string place, string? scope = null, string? pattern = null) =>
        new(pattern is null ? WorkWords.Rule : WorkWords.RuleWith, pattern is null ? null : new Dictionary<string, string> { ["pattern"] = pattern },
            Said(("answer", AnswerWords(answer)), ("role", Wording.Role(role)), ("scope", ScopeWords(WorkWords.RuleScope, place, scope))));

    /// <summary>A rule's scope in words: the machine as everywhere; the card names a room as one, and Settings, which holds the place alone (a repository's and a
    /// workspace's look alike), says any other by its name.</summary>
    static Words ScopeWords(string family, string place, string? scope) => place == "machine" ? new(family + "machine")
        : new(family + (scope == "room" ? "room" : "place"), null, Said(("place", Wording.Place(place))));

    /// <summary>A rule's answer in words: allowed, reviewed by a role, asked of the owner.</summary>
    internal static Words AnswerWords(string answer) => answer.StartsWith(Policy.Reviewed, StringComparison.Ordinal)
        ? new(WorkWords.RuleReview, null, Said(("reviewer", Wording.Role(answer[Policy.Reviewed.Length..])))) : new(WorkWords.RuleAnswer + answer);

    /// <summary>The field rules' patterns are typed in, a line each: the words that say what a pattern may hold.</summary>
    internal static FormSpec PatternForm(Kernel.Rows.Act send, IReadOnlyList<string> patterns) => new(send, PatternField,
        new Words(WorkWords.RulePattern, new Dictionary<string, string> { ["repo"] = "{repo}/**" }), patterns.Count, Initial: string.Join('\n', patterns));

    /// <summary>One wait is one row: the holder's (Waiting), the owner's or the final exit's (NeedsYou, with yes and no), then Done or
    /// Failed by how it ended. Under it stand, while nobody can answer it, each holder tried and why (its detail ends naming them), what was put to the holder (a well under its
    /// caption), what the asker asked to run (a well under its caption, where the question carries it) and the bus's requests it opened; a wait at a holder is its open request's to say.
    /// A question that names an act kind is said in the policy's words: the kind as its title (a landing's decision a title of its own) and, as its detail, what yes and no do (a
    /// landing's, a decision's, a review's, a publishing's, else the places a permission ask names); its <see cref="Question.What"/> and the asker's English (what yes and no do, where to look, how it is known) are its holder's prompt's,
    /// never a row's. An agent's ask to a role (<paramref name="talk"/> says its asker is a line's agent) is agents' talk: one folded line, the asker, who answered and the
    /// outcome, opening to what was put to the holder, its requests and the answer, whose words stand there once, and only where they are an agent's or a plugin's own;
    /// one nobody could answer is the owner's card.</summary>
    public static IReadOnlyList<Row> QuestionRows(IReadOnlyList<QuestionState> questions, DateTimeOffset now, Func<string?, Words> who, Func<string?, bool> own, Func<string?, bool> talk,
        Func<string?, IReadOnlyList<string>>? reviewers = null) =>
        questions.SelectMany(q =>
        {
            var a = q.Asked;
            static Dictionary<string, string> args(params (string, string)[] pairs) => pairs.ToDictionary(p => p.Item1, p => p.Item2);
            var asker = new Dictionary<string, Words> { ["asker"] = who(a.AskerActor) };
            var kinded = a.ActKind is not null;
            // Delivery's, put to a role (a landing it could not decide, a requirement passed up as a review), and a builder's say: it says what yes and no do wherever it is
            // held, and at an exit or a vacancy leads with since or until and ends naming what was tried, as any question does there. A say is agents' talk until its
            // exit, so only its exit's words are ever drawn.
            string[]? decided = a.ActKind == Answerers.Review ? [WorkWords.ReviewDetail, WorkWords.ReviewExit, WorkWords.ReviewVacant]
                : a is { ActKind: Answerers.Land, ToOwner: false } ? [WorkWords.LandDecideDetail, WorkWords.LandDecideExit, WorkWords.LandDecideVacant]
                : a.ActKind == SupervisorQuestions.Said ? [WorkWords.SayExit, WorkWords.SayExit, WorkWords.SayExit] : null;
            var held = q.Held switch { "exit" => args(("since", q.Since.ToString("u"))), "vacant" => args(("until", q.VacantUntil?.ToString("u") ?? "")), _ => null };
            var does = decided is { } keys ? keys[q.Held switch { "exit" => 1, "vacant" => 2, _ => 0 }]
                : a.ActKind switch { Answerers.Land => WorkWords.LandDetail, Intake.Publish => WorkWords.PublishDetail, _ => a.Places is { Length: > 0 } ? WorkWords.PermissionDetail : WorkWords.PermissionDetailBare };
            // An agent's ask to a role, and a builder's say however it is asked, are agents' talk until the exit, where each is the owner's decision card.
            var talking = a is { Role: not null, ToOwner: false } && q.Held != "exit" && (a.ActKind is null && talk(a.AskerActor) || a.ActKind == SupervisorQuestions.Said);
            Text detail = q.Answer is { } done ? Answered(done, who, own(done.By))
                : q.Taken ? Text.Of(WorkWords.WithdrawnDetail)
                : decided is null && q.Held is "exit" or "vacant" ? Text.Of(q.Held == "exit" ? WorkWords.ExitDetail : WorkWords.VacantDetail, held)
                : new Text(new Words(kinded ? does : WorkWords.QuestionDetail, decided is not null ? held : does == WorkWords.PermissionDetail && kinded ? args(("places", a.Places!)) : null, asker), null);
            var state = q.Answer is { } ended ? ended.Outcome is Kernel.Outcome.Pass or Kernel.Outcome.Refused ? RowState.Done : RowState.Failed
                : q.Taken ? RowState.Off : q.Held is "role" or "vacant" ? RowState.Waiting : RowState.NeedsYou;
            var open = q is { Answer: null, Taken: false };
            var waits = !open || q.Held == "role" ? null : q.Held == "vacant" ? new Text(new Words(WorkWords.WaitsVacant, args(("until", q.VacantUntil?.ToString("u") ?? "")), Said(("role", Wording.Role(a.Role ?? "")))), null)
                : Text.Of(WorkWords.WaitsOwner);
            var rows = new List<Row>();
            Row Well(string id, string kind, string text, Text caption) => new(id, kind, q.Version, Text.Written(text), caption, RowState.Idle, null, q.Since, null, [], new Evidence("said", q.Since, null), [], Shape.Well, a.Subject);
            if (open && q.Held is "exit" or "vacant")   // first under the detail, which ends naming them
                rows.AddRange(q.Tried.Select((t, n) => new Row($"tried/{q.Id}/{n}", "tried", q.Version, new Text(new Words(WorkWords.Tried + t.Reason, null, Said(("role", Wording.Role(t.Role)), ("place", Wording.Place(t.Place)))), null), null,
                    RowState.Off, null, null, null, [], new Evidence("read", q.Since, null), [], Shape.Line, a.Subject)));
            // What Daoris put to the holder is folded aside, a row of its own that the card opens on a press; the card says what was asked and what came back.
            if (q.Prompt is { } prompt) rows.Add(Well($"prompt/{q.Id}", "prompt", prompt, Text.Of(WorkWords.PromptTitle)));
            static string n(int count) => count.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (a.Evidence is { } evidence)   // whole, or past its bound saying how long it was; captioned by what is decided on: a commit to land, a piece, else what was asked to run
                rows.Add(Well($"evidence/{q.Id}", "evidence", evidence, new Text(a.EvidenceLength is { } whole ? new Words(WorkWords.EvidenceCut, args(("length", n(whole)), ("shown", n(evidence.Length))), asker)
                    : a.ActKind switch { Answerers.Land or Answerers.Review => new Words(WorkWords.EvidenceLand), Intake.Publish => new Words(WorkWords.EvidencePiece), SupervisorQuestions.Said => new Words(WorkWords.EvidenceSaid),
                        _ => new Words(WorkWords.Evidence, null, asker) }, null)));
            var requests = (q.Requests ?? []).Select(r => $"request/{r}").ToList();
            if (talking && q.Answer is { } told)   // the answer's words stand here once, where they are its answerer's own, the row saying who answered beneath them; else the row says it
            {
                var said = told.Reason is null && own(told.By);
                rows.Add(new Row($"answer/{q.Id}", "answer", q.Version, said ? Text.Written(told.Words) : Answered(told, who, false), said ? Answered(told, who, false) : null,
                    state, null, q.Since, null, [], new Evidence("said", q.Since, told.Tier), [], Shape.Line, a.Subject));
            }
            var parts = new Dictionary<string, Words> { ["asker"] = who(a.AskerActor), ["holder"] = q.Answer is { } by ? who(by.By) : q.Holder is { } h ? Kernel.Actors.Worded(ActorKind.Agent, h.Role, null, h.Agent) : Kernel.Actors.Worded(ActorKind.Agent, a.Role) };
            if (q.Answer is { } o) parts["outcome"] = o.Outcome.Worded();
            var title = talking && !kinded ? new Text(new Words(q.Answer is null ? WorkWords.TalkAsking : WorkWords.TalkAsk, null, parts), null)   // a say's talk keeps its kind's title
                : a is { ActKind: Answerers.Land, ToOwner: false } ? Text.Of(WorkWords.LandDecide) : kinded ? Text.Of(WorkWords.Kind + a.ActKind) : Text.Written(a.What);   // a landing's decision has a title of its own
            var children = rows.Where(r => r.Kind is not "answer").Select(r => r.Id).Concat(requests).Concat(rows.Where(r => r.Kind is "answer").Select(r => r.Id));
            var answers = open && q.Held is "owner" or "exit" ? Answers(a, reviewers ?? (_ => [])) : [];
            var card = new Row($"question/{q.Id}", "question", q.Version, title, talking ? null : detail, state, waits, q.Since, a.Deadline, answers,
                new Evidence("said", q.Since, q.Answer?.Tier), [.. children], talking ? Shape.Fold : Shape.Card, a.Subject,
                Form: a.Suggestion is { } s && answers.Count > 2 ? PatternForm(answers[1], s.Patterns) : null);   // every always reads the field, a rule a line; its first is its send
            return rows.Prepend(card);
        }).ToList();

    static Dictionary<string, Words> Said(params (string Name, Words Part)[] parts) => parts.ToDictionary(p => p.Name, p => p.Part);

    /// <summary>How a question was answered: the outcome and who answered as catalogue words, with the words it was answered with only where <paramref name="said"/>
    /// (they are an agent's or a plugin's own, and no other row says them); one Daoris read rather than its answerer said is said by its reason.</summary>
    static Text Answered(QuestionAnswer done, Func<string?, Words> who, bool said) => done.Reason is { } reason
        ? new(new Words(WorkWords.AnswerReason + reason, null, new Dictionary<string, Words> { ["outcome"] = done.Outcome.Worded(), ["by"] = who(done.By) }), null)
        : Ended(WorkWords.AnswerDetail, WorkWords.AnswerDetailBare, done.Outcome, done.Words, done.By, who, said);

    /// <summary>How an answer or a request ended: the outcome and who ended it, as catalogue words, and the words it was ended with only where <paramref name="said"/>
    /// says they are that actor's own (an agent's or a plugin's) and stand nowhere else; the owner's press and a unit's job say it by the outcome alone, so no English of Daoris's shows.</summary>
    static Text Ended(string key, string bare, Kernel.Outcome outcome, string words, string by, Func<string?, Words> who, bool said) =>
        new(new Words(said ? key : bare, said ? new Dictionary<string, string> { ["words"] = words } : null, new Dictionary<string, Words> { ["outcome"] = outcome.Worded(), ["by"] = who(by) }), null);

    /// <summary>Each request the bus opened for a question (kind `request`, about the question's line or run, under its question's row), read from the bus, never re-derived:
    /// whom it asked; while open, who answers, then who is next (<paramref name="next"/>, else the owner) and until when; once ended, the outcome and who ended it, and
    /// the words only where they are not the answer's (the answer's row or card says those). A request is a row while its question is (<see cref="Bounded"/>); the
    /// rail's Calls card and the line's story show them. One whose question a line's agent asked (<paramref name="talk"/>) and had answered is of class `call`: the call
    /// the line wrote of it holds it, so where that call is no longer shown it is counted with it, not again.</summary>
    public static IReadOnlyList<Row> RequestRows(IReadOnlyList<QuestionState> questions, Func<string, RequestState?> request, Func<string?, Words> who, Func<string?, bool> own, Func<string?, bool> talk, Func<QuestionState, Words?> next) =>
        [.. questions.SelectMany(q => (q.Requests ?? []).Select(request).OfType<RequestState>().Select(r => (Q: q, R: r))).Select(x =>
        {
            var (q, r) = x;
            var role = r.Asked.Answerer.StartsWith("role:", StringComparison.Ordinal) ? r.Asked.Answerer["role:".Length..].Split('@')[0] : null;
            var asked = Kernel.Actors.Worded(ActorKind.Agent, role);
            var answers = q.Request == r.Id && q.Holder is { } h ? Kernel.Actors.Worded(ActorKind.Agent, h.Role, null, h.Agent) : asked;
            Text? waits = r.End is null ? new Text(new Words(WorkWords.WaitsRequest, null, new Dictionary<string, Words> { ["who"] = answers, ["next"] = next(q) ?? Kernel.Actors.Worded(ActorKind.Owner) }), null) : null;
            var byAnswer = q.Answer is not null && q.Request == r.Id;   // the request the answer ended
            Text? ended = r.End is { } end ? Ended(WorkWords.RequestEnded, WorkWords.RequestEndedBare, end.Outcome, end.Words, end.By, who, own(end.By) && !byAnswer) : null;
            var state = r.End?.Outcome switch { null => RowState.Waiting, Kernel.Outcome.Pass or Kernel.Outcome.Red => RowState.Done, Kernel.Outcome.Refused => RowState.Off, _ => RowState.Failed };
            return new Row($"request/{r.Id}", "request", q.Version * 2 + (r.End is null ? 0 : 1), new Text(new Words(WorkWords.RequestTitle, null, new Dictionary<string, Words> { ["who"] = asked }), null),
                ended, state, waits, r.Opened, r.End is null ? r.Asked.Deadline : null, [], new Evidence("read", r.End?.At ?? r.Opened, r.End?.Tier), [], Shape.Line, q.Asked.Subject,
                Class: q.Answer is not null && talk(q.Asked.AskerActor) ? "call" : null);   // its end alone raises its version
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
    /// as a commit, which is code's measure, or not yet. The requirement is met when every quest landed, failed when all closed and one did not, and working until then;
    /// it is known as of its newest quest, or its ask with none yet.</summary>
    public static IReadOnlyList<Row> NeedRows(IReadOnlyList<AskState> asks, IReadOnlyList<QuestState> quests) =>
        asks.SelectMany(a =>
        {
            var mine = quests.Where(q => q.Ask == a.Id).ToList();   // the ledger lists the quests as they were published
            var state = mine.Count == 0 ? RowState.Waiting : mine.All(q => q.Phase == Phase.Done) ? RowState.Done : mine.All(q => q.Phase is Phase.Done or Phase.Declined) ? RowState.Failed : RowState.Working;
            var known = new Evidence("read", mine.Count == 0 ? a.Since : mine.Max(q => q.Since), null);   // read from the ledger: nothing checks what a requirement should show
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
