using Daoris.Access;
using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Work;

/// <summary>One kind of this unit's rows. Rows are built from the ledger's folds and published through the kernel's <see cref="RowFeed"/>; a change reaches
/// watchers when the unit calls <see cref="Refresh"/> after a write. A row the build no longer holds (a holder whose question is answered) is removed. A row is
/// sent again whenever its build's version rises or what it says changed (who is next after a holder changes with the casting alone); a first sight is at its
/// build's version.</summary>
sealed class WorkRows(string kind, Func<IReadOnlyList<Row>> build, Func<Row, Press, CancellationToken, Task<Words?>>? act = null) : IRowSource
{
    readonly RowFeed feed = new(0, build);

    public string Kind => kind;

    public IAsyncEnumerable<RowChange> Watch(CancellationToken ct) => feed.Watch(ct);

    public async Task<Answer> PressAsync(Press press, CancellationToken ct)
    {
        if (feed.Find(press.RowId) is not { } row) return new Answer(null, WorkWords.Say(WorkWords.RefusedRow));
        if (press.Version is { } seen && seen != row.Version) return new Answer(null, WorkWords.Say(WorkWords.RefusedVersion));
        if (act is null || !row.Offers(press.Verb)) return new Answer(null, WorkWords.Say(WorkWords.RefusedVerb));
        if (await act(row, press, ct) is { } refusal) return new Answer(null, refusal);
        return new Answer(feed.Find(press.RowId) ?? row, null);   // a row the press settled may be gone: it is answered as it was pressed
    }

    public void Refresh() => feed.Refresh();

    /// <summary>The holder of a role a question stands at is an actor of the session the question is about, for as long as it stands: its role, the agent and account it is cast to,
    /// and since when. The row goes with the answer.</summary>
    public static IReadOnlyList<Row> HolderRows(IReadOnlyList<QuestionState> questions) =>
        questions.Where(q => q.Answer is null && q.Held == "role" && q.Holder is not null).Select(q =>
            new Row($"holder/{q.Id}", "holder", q.Version, new Text(Wording.Role(q.Holder!.Role), null),
                Text.Of(WorkWords.HolderOn, new Dictionary<string, string> { ["agent"] = q.Holder.Agent, ["account"] = q.Holder.Account }), RowState.Working, null, q.Since, q.Asked.Deadline, [],
                new Evidence("read", q.Since, q.Holder.Model), [], Shape.Agent, q.Asked.Subject)).ToList();

    /// <summary>How many of a subject's ended questions stay rows, the newest; its open ones always do.</summary>
    public const int EndedShown = 20;

    /// <summary>The figure on a subject's row that counts its ended questions no row shows.</summary>
    public const string QuestionsEarlier = "questions-earlier";

    /// <summary>What a question is counted against: the first segment of what it is about, its session (with what the session's supervisor was asked `about` it) or its ask
    /// (with its pieces); a review Delivery asked (its asker `delivery:<session>`, its subject `<session>/<commit>/…`) is counted apart as `review/<session>`, since the
    /// session's row shares the first segment and outlives the landing's row.</summary>
    public static string SubjectOf(QuestionState q) => (q.Asked.Asker.StartsWith("delivery:", StringComparison.Ordinal) ? "review/" : "") + q.Asked.Subject.Split('/')[0];

    /// <summary>The questions that stand as rows, so a home's rows do not grow with its life: each open one, and of each subject's (<see cref="SubjectOf"/>)
    /// answered or withdrawn ones the newest <see cref="EndedShown"/>, by their last fact; Earlier counts, by subject, those left out. The ended questions of a
    /// subject whose own row has left the window (<paramref name="gone"/>: a landing finished more than a day ago) leave with it and are counted nowhere.</summary>
    public static (IReadOnlyList<QuestionState> Shown, IReadOnlyDictionary<string, long> Earlier) Bounded(IReadOnlyList<QuestionState> questions, Func<string, bool>? gone = null)
    {
        var ended = questions.Where(q => q.Answer is not null || q.Withdrawn).GroupBy(SubjectOf).Select(g => (Ended: g, Gone: g.Key.StartsWith("review/", StringComparison.Ordinal) && gone?.Invoke(g.Key["review/".Length..]) == true)).ToList();
        var earlier = ended.Where(g => !g.Gone).SelectMany(g => g.Ended.OrderByDescending(q => q.Last).Skip(EndedShown)).ToList();
        var ids = ended.Where(g => g.Gone).SelectMany(g => g.Ended).Concat(earlier).Select(q => q.Id).ToHashSet();
        return ([.. questions.Where(q => !ids.Contains(q.Id))], earlier.GroupBy(SubjectOf).ToDictionary(g => g.Key, g => (long)g.Count()));
    }

    /// <summary>What was said with the sessions opened for it, known as of the newest of it and them (never the moment it is read, so a row nothing changed is not sent
    /// again): its sessions as the rows they run as (`line/<id>`, which Sessions publishes) and the figures `done` and `total` of them, counting the questions about it no row shows.
    /// The window draws it as a thread; a session whose row is not published is counted and has no child.</summary>
    public static IReadOnlyList<Row> AskRows(IReadOnlyList<SaidState> asks, IReadOnlyList<SessionState> sessions, IReadOnlyDictionary<string, long>? earlier = null) =>
        asks.Select(a =>
        {
            var mine = sessions.Where(q => q.Said == a.Id).ToList();
            var closed = mine.Count(q => q.Exited);
            var state = mine.Count == 0 ? RowState.Idle :   // no session was opened for it: nothing waits
                closed == mine.Count ? RowState.Done : RowState.Working;
            var figures = new Dictionary<string, long> { ["done"] = closed, ["total"] = mine.Count };
            if (earlier?.GetValueOrDefault(a.Id) is > 0 and var n) figures[QuestionsEarlier] = n;
            return new Row($"ask/{a.Id}", "ask", a.Version, Text.Written(a.Words), null, state, null, null, null, [],
                new Evidence("read", mine.Select(q => q.Since).Append(a.Since).Max(), null), [.. mine.Select(q => $"line/{q.Id}")]) with { Since = a.Since, Figures = figures };
        }).ToList();

    static readonly IReadOnlyList<Kernel.Rows.RowAction> YesNo = [new Kernel.Rows.RowAction("yes", WorkWords.Say(WorkWords.ActYes), true), new Kernel.Rows.RowAction("no", WorkWords.Say(WorkWords.ActNo), true)];

    /// <summary>The payload key of the pattern a root's "always" keeps, and of a rule's edit in Settings.</summary>
    internal const string PatternField = "pattern";

    /// <summary>Root's answers: yes and no, worded Yes and No where the card is a judgement; to a permission ask Once, *From now on* (the <paramref name="granted"/> allows and the link to the rules in Settings), No, then *Never* (its denies), in that order. A card that changes
    /// the rules or the roles (`grant`, `configure`) or has none left to offer is Once and No alone: a standing power is given in Settings.</summary>
    static IReadOnlyList<Kernel.Rows.RowAction> Answers(Question a, IReadOnlyList<Kernel.Rows.RowAction> granted) => a.ActKind is Acts.Configure or Acts.Grant ? [new("yes", WorkWords.Say(WorkWords.ActOnce), true), YesNo[1]]
        : a.ActKind != Call.Run && a.Suggestion is null ? YesNo
        : [new("yes", WorkWords.Say(WorkWords.ActOnce), true, Tip: WorkWords.Say(WorkWords.OnceTip)), .. granted.Where(g => !g.Verb.StartsWith(Policy.Never, StringComparison.Ordinal)), YesNo[1] with { Tip = WorkWords.Say(WorkWords.NoTip) }, .. granted.Where(g => g.Verb.StartsWith(Policy.Never, StringComparison.Ordinal))];

    /// <summary>The answers that write a rule, each a rule for the asking role: <see cref="Policy.Offers"/>, in its order (for the asking session only where the ledger holds it open: <paramref name="session"/>; then the items of one menu, *Always…*), only the verbs
    /// <paramref name="effective"/> says take effect (none given: every one).</summary>
    static IReadOnlyList<Kernel.Rows.RowAction> Grants(Question a, bool session, IReadOnlySet<string>? effective)
    {
        if (a.Suggestion is not { } s) return [];
        var from = WorkWords.Say(WorkWords.Always);
        List<Kernel.Rows.RowAction> items = [.. Policy.Offers(a.Place, s.Role, s.Act, session ? "" : null, s.Patterns, default).Where(o => effective?.Contains(o.Verb) != false).Select(o =>
        {
            var tip = RuleWords(o.Effect == Effect.Deny ? Policy.Deny : Policy.Allow, o.Effect == Effect.Deny ? Policy.AnyRole : s.Role, o.Place, o.Scope);
            if (o.Effect == Effect.Deny)   // *Never*: one item of its menu a scope, refusing every role
                return new Kernel.Rows.RowAction(o.Verb, ScopeWords(WorkWords.NeverIn, o.Place, o.Scope), true, Tip: tip, Menu: WorkWords.Say(WorkWords.Never));
            return new Kernel.Rows.RowAction(o.Verb, o.Verb.StartsWith(Policy.Always, StringComparison.Ordinal) ? ScopeWords(WorkWords.AlwaysAt, o.Place, o.Scope)
                : WorkWords.Say(o.Verb == Policy.Session ? WorkWords.ActSession : WorkWords.ActFor + o.Verb[Policy.For.Length..]), true, Tip: tip, Menu: from);   // one list, no headings
        })];
        var last = items.FindLastIndex(x => x.Menu == from);
        if (last >= 0) items.Insert(last + 1, new("to-role", WorkWords.Say(WorkWords.ToRole), false, Menu: from, Opens: "settings/risk"));   // a class of asks handed to a role is a rule drafted in Settings
        return items;
    }

    /// <summary>A card whose grants a stricter rule would leave without effect: its asker and the rule that still decides, in Settings' own words.</summary>
    static Words Beneath(Rule stricter, Dictionary<string, Words> asker)
    {
        var rule = RuleWords(Policy.Wire(stricter), stricter.Role, stricter.Place, null, stricter.Pattern ?? "");
        return new(WorkWords.PermissionBeneath, rule.Args, new Dictionary<string, Words>(rule.Parts!) { ["asker"] = asker["asker"] });
    }

    /// <summary>A rule in words, as the card's always and Settings say it: its answer (allowed, reviewed by a role, asked of root) for its role in its scope, and in
    /// Settings its pattern first.</summary>
    internal static Words RuleWords(string answer, string role, string place, string? scope = null, string? pattern = null) =>
        new(pattern is null ? WorkWords.Rule : WorkWords.RuleWith, pattern is null ? null : new Dictionary<string, string> { ["pattern"] = pattern },
            Said(("answer", AnswerWords(answer)), ("role", role == "*" ? new Words(WorkWords.RuleAnyRole) : Wording.Role(role)), ("scope", ScopeWords(WorkWords.RuleScope, place, scope))));

    /// <summary>A rule's scope in words: the machine as everywhere; the card names a group as one, and Settings, which holds the place alone (a repository's and a
    /// workspace's look alike), says any other by its name.</summary>
    internal static Words ScopeWords(string family, string place, string? scope) => place == "machine" ? new(family + "machine")
        : new(family + (scope == "group" ? "group" : "place"), null, Said(("place", Wording.Place(place))));

    /// <summary>A rule's answer in words: allowed, reviewed by a role, asked of root.</summary>
    internal static Words AnswerWords(string answer) => answer.StartsWith(Policy.Reviewed, StringComparison.Ordinal)
        ? new(WorkWords.RuleReview, null, Said(("reviewer", Wording.Role(answer[Policy.Reviewed.Length..])))) : new(WorkWords.RuleAnswer + answer);

    /// <summary>The field rules' patterns are typed in, a line each: the words that say what a pattern may hold.</summary>
    internal static FormSpec PatternForm(Kernel.Rows.RowAction send, IReadOnlyList<string> patterns, bool card = false) => new(send, PatternField,
        card ? WorkWords.Say(WorkWords.Matches) : new Words(WorkWords.RulePattern, new Dictionary<string, string> { ["repo"] = "{repo}/**" }), patterns.Count, Initial: string.Join('\n', patterns));

    /// <summary>One wait is one row: the holder's (Waiting), a vacant one's (NeedsYou, its deadline the vacancy's end, no act), root's or the final exit's (NeedsYou, with yes and no), then Done or
    /// Failed by how it ended. Under it stand, while nobody can answer it, each holder tried and why (its detail ends naming them), what was put to the holder (a well under its
    /// caption), what the asker asked to run (a well under its caption, where the question carries it) and the bus's requests it opened; a wait at a holder is its open request's to say, except while the holder's session waits for the machine (<paramref name="machine"/>, by the question's id): the
    /// card then says why, until when.
    /// A question that names an act kind is said in the policy's words: the kind as its title (a landing's decision a title of its own) and, as its detail, what yes and no do (a
    /// landing's, a decision's, a review's, a publishing's, else the places a permission ask names); its <see cref="Question.What"/> and the asker's English (what yes and no do, where to look, how it is known) are its holder's prompt's,
    /// never a row's. An agent's ask to a role (<paramref name="talk"/> says its asker is a session's agent) is agents' talk: one folded line, the asker, who answered and the
    /// outcome, opening to what was put to the holder, its requests and the answer, whose words stand there once, and only where they are an agent's or a plugin's own;
    /// one nobody could answer is root's card.</summary>
    public static IReadOnlyList<Row> QuestionRows(IReadOnlyList<QuestionState> questions, Func<string?, Words> who, Func<string?, bool> own, Func<string?, bool> talk,
        Func<string?, bool>? sessionOpen = null, Func<Question, IReadOnlySet<string>>? effective = null,
        Func<string, (string Name, Words Why, DateTimeOffset Until)?>? machine = null) =>
        questions.SelectMany(q =>
        {
            var a = q.Asked;
            static Dictionary<string, string> args(params (string, string)[] pairs) => pairs.ToDictionary(p => p.Item1, p => p.Item2);
            var asker = new Dictionary<string, Words> { ["asker"] = who(a.AskerActor) };
            var kinded = a.ActKind is not null;
            // Delivery's, put to a role (a landing it could not decide, a requirement passed up as a check), and a builder's say: it says what yes and no do wherever it is
            // held, and at an exit or a vacancy leads with since or until and ends naming what was tried, as any question does there. A say is agents' talk until its
            // exit, so only its exit's words are ever drawn.
            string[]? decided = a.ActKind == Reviews.Check ? [WorkWords.CheckDetail, WorkWords.CheckExit, WorkWords.CheckVacant]
                : a is { ActKind: IReviews.Land, ToRoot: false } ? [WorkWords.LandDecideDetail, WorkWords.LandDecideExit, WorkWords.LandDecideVacant]
                : a.ActKind == Question.Say ? [WorkWords.SayExit, WorkWords.SayExit, WorkWords.SayExit] : null;
            var held = q.Held switch { "exit" => new Dictionary<string, DateTimeOffset> { ["since"] = q.Since }, "vacant" when q.VacantUntil is { } until => new Dictionary<string, DateTimeOffset> { ["until"] = until }, _ => null };   // typed times, drawn in the reader's local time
            var does = decided is { } keys ? keys[q.Held switch { "exit" => 1, "vacant" => 2, _ => 0 }]
                : a.ActKind switch { IReviews.Land => a.Named ? WorkWords.LandDetailNamed : WorkWords.LandDetail, Call.Part => WorkWords.PublishDetail, Acts.Configure => WorkWords.ConfigureDetail, _ => a.Places is { Length: > 0 } ? WorkWords.PermissionDetail : WorkWords.PermissionDetailBare };
            var granted = Grants(a, sessionOpen?.Invoke(a.AskerActor) == true, effective?.Invoke(a));   // what a card may offer to write a rule, each answer only where it changes the decision
            var lapsed = kinded && a.Ended is not null && does is WorkWords.PermissionDetail or WorkWords.PermissionDetailBare or WorkWords.ConfigureDetail;   // an earlier grant ended: the detail begins by saying so
            // An agent's ask to a role, and a builder's say however it is asked, are agents' talk while a holder has it; vacant or at the exit, each is root's card.
            var talking = a is { Role: not null, ToRoot: false } && q.Held is not ("exit" or "vacant") && (a.ActKind is null && talk(a.AskerActor) || a.ActKind == Question.Say);
            // At an exit or a vacancy the detail ends naming what was tried: `{tried}` is that heading where a role was tried and nothing where none could run, so a card never ends on a colon.
            Words WithTried(Words w) => q.Held is not ("exit" or "vacant") ? w : q.Tried.Count > 0 ? w with { Parts = new Dictionary<string, Words>(w.Parts ?? new Dictionary<string, Words>()) { ["tried"] = new Words(WorkWords.Tried + "head") } }
                : w with { Args = new Dictionary<string, string>(w.Args ?? new Dictionary<string, string>()) { ["tried"] = "" } };
            Text? detail = q.Answer is { } done ? Answered(done, who, own(done.By))
                : q.Withdrawn ? Text.Of(WorkWords.WithdrawnDetail)
                : decided is null && q.Held is "exit" or "vacant" ? new Text(WithTried(new Words(q.Held == "exit" ? WorkWords.ExitDetail : WorkWords.VacantDetail, null, null, held)), null)
                : a.Suggestion?.Beneath is { } stricter && granted.Count == 0 ? new Text(Beneath(stricter, asker), null)
                : a.ActKind == Call.Run && decided is null ? a.Ended is { } ended0 ? new Text(new Words(WorkWords.PermissionEnded, null, null, new Dictionary<string, DateTimeOffset> { ["until"] = ended0 }), null) : null   // the headline and the answers' tips say it all
                : new Text(WithTried(new Words(kinded ? does + (lapsed ? ".ended" : "") : WorkWords.QuestionDetail, decided is null && does == WorkWords.PermissionDetail && kinded ? args(("places", a.Places!)) : null, asker,
                    decided is not null ? held : lapsed ? new Dictionary<string, DateTimeOffset> { ["until"] = a.Ended!.Value } : null)), null);
            var state = q.Answer is { } ended ? ended.Outcome is Kernel.Outcome.Pass or Kernel.Outcome.Refused ? RowState.Done : RowState.Failed
                : q.Withdrawn ? RowState.Off : q.Held == "role" ? RowState.Waiting : RowState.NeedsYou;   // a vacant one stands on Home and the strip with whom it waits for and until when, as its exit will
            var open = q is { Answer: null, Withdrawn: false };
            var machined = open && q.Held == "role" ? machine?.Invoke(q.Id) : null;   // its holder's session not yet admitted: why, and until when it may wait
            var waits = machined is { } m ? new Text(m.Why, null) : !open || q.Held == "role" ? null : q.Held == "vacant" ? new Text(new Words(WorkWords.WaitsVacant, null, Said(("role", Wording.Role(a.Role ?? ""))), q.VacantUntil is { } wait ? new Dictionary<string, DateTimeOffset> { ["until"] = wait } : null), null)
                : Text.Of(WorkWords.WaitsRoot);
            var rows = new List<Row>();
            Row Well(string id, string kind, string text, Text caption) => new(id, kind, q.Version, Text.Written(text), caption, RowState.Idle, null, q.Since, null, [], new Evidence("said", q.Since, null), [], Shape.Well, a.Subject);
            if (open && q.Held is "exit" or "vacant")
                rows.AddRange(q.Tried.Select((t, n) => new Row($"tried/{q.Id}/{n}", "tried", q.Version, new Text(new Words(WorkWords.Tried + t.Reason, null, Said(("role", Wording.Role(t.Role)), ("place", Wording.Place(t.Place)))), null), null,
                    RowState.Off, null, null, null, [], new Evidence("read", q.Since, null), [], Shape.Inline, a.Subject)));
            // What Daoris put to the holder is folded aside, a row of its own that the card opens on a press; the card says what was asked and what came back.
            if (q.Prompt is { } prompt) rows.Add(Well($"prompt/{q.Id}", "prompt", prompt, Text.Of(WorkWords.PromptTitle)));
            static string n(int count) => count.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (a.Evidence is { } evidence)   // whole, or past its bound saying how long it was; captioned by what is decided on: a commit to land, a piece, else what was asked to run
                rows.Add(Well($"evidence/{q.Id}", "evidence", evidence, new Text(new Words(a.ActKind switch { IReviews.Land or Reviews.Check => a.EvidenceLength is null ? WorkWords.EvidenceLand : WorkWords.EvidenceLandCut,
                    Call.Part => a.EvidenceLength is null ? WorkWords.EvidencePiece : WorkWords.EvidencePieceCut, Question.Say => a.EvidenceLength is null ? WorkWords.EvidenceSaid : WorkWords.EvidenceSaidCut, _ => a.EvidenceLength is null ? WorkWords.Evidence : WorkWords.EvidenceCut },
                    args(("lines", n(evidence.Count(c => c == (char)10) + 1)), ("length", n(a.EvidenceLength ?? 0)), ("shown", n(evidence.Length))), asker), null)));   // its lines counted, so none can hide past the well's end; past its bound each kind's caption has its cut variant
            var requests = (q.Requests ?? []).Select(r => $"request/{r}").ToList();
            if (talking && q.Answer is { } told)   // the answer's words stand here once, where they are its answerer's own, the row saying who answered beneath them; else the row says it
            {
                var said = told.Reason is null && own(told.By);
                rows.Add(new Row($"answer/{q.Id}", "answer", q.Version, said ? Text.Written(told.Words) : Answered(told, who, false), said ? Answered(told, who, false) : null,
                    state, null, q.Since, null, [], new Evidence("said", q.Since, told.Tier), [], Shape.Inline, a.Subject));
            }
            var parts = new Dictionary<string, Words> { ["asker"] = who(a.AskerActor), ["holder"] = q.Answer is { } by ? who(by.By) : q.Holder is { } h ? Kernel.Actors.Worded(ActorKind.Agent, h.Role, agent: h.Agent) : Kernel.Actors.Worded(ActorKind.Agent, a.Role) };
            if (q.Answer is { } o) parts["outcome"] = o.Outcome.Worded();
            var title = talking && !kinded ? new Text(new Words(q.Answer is null ? WorkWords.TalkAsking : WorkWords.TalkAsk, null, parts), null)   // a say's talk keeps its kind's title
                : a is { ActKind: IReviews.Land, ToRoot: false } ? Text.Of(WorkWords.LandDecide) : a.ActKind == Call.Run ? new Text(Headline(a), null) : kinded ? Text.Of(WorkWords.Kind + a.ActKind) : Text.Written(a.What);   // a landing's decision has a title of its own
            var children = rows.Where(r => r.Kind is not "answer").Select(r => r.Id).Concat(requests).Concat(rows.Where(r => r.Kind is "answer").Select(r => r.Id));
            var answers = open && q.Held is "root" or "exit" ? Answers(a, granted) : [];
            var card = new Row($"question/{q.Id}", "question", q.Version, title, talking ? null : detail, state, waits, q.Since, machined?.Until ?? (open && q.Held == "vacant" ? q.VacantUntil : a.Deadline), answers,
                new Evidence("said", q.Since, q.Answer?.Tier), [.. children], talking ? Shape.Fold : Shape.Card, a.Subject,
                Form: a.Suggestion is { Act: null, Beneath: null } s && answers.FirstOrDefault(x => x.Verb.StartsWith(Policy.Always, StringComparison.Ordinal)) is { } send ? PatternForm(send, s.Patterns, card: true) : null,
                Class: open && q.Held is "root" or "exit" && machined is null && !talking ? "denied" : null);   // only the plain wait on root ends in a denial at its deadline: the page draws the countdown chip there   // every grant reads the field, a rule a line; the first always is its send
            return rows.Prepend(card);
        }).ToList();

    static readonly HashSet<string> Editing = ["Edit", "MultiEdit", "Write", "NotebookEdit"];

    /// <summary>A permission ask's headline: who wants what, and where (the repository it asks at, the machine saying none): a command, files edited, or the tool by name.</summary>
    static Words Headline(Question a)
    {
        var place = Casting.Normalize(a.Place);
        var role = Wording.Role(a.Principal ?? "caller");
        var who = place == "machine" ? new Words(WorkWords.HeadlineHere, null, Said(("role", role))) : new Words(WorkWords.HeadlineIn, null, Said(("role", role), ("place", Wording.Place(place))));
        var parts = Said(("who", who));
        if (a.Tool is { } tool && Editing.Contains(tool))
            return new(WorkWords.HeadlineEdit, new Dictionary<string, string> { ["n"] = (a.Places is { Length: > 0 } p ? p.Split(", ").Length : 1).ToString(System.Globalization.CultureInfo.InvariantCulture) }, parts);
        return a.Tool is { } named && named != "Bash" ? new(WorkWords.HeadlineUse, new Dictionary<string, string> { ["tool"] = named }, parts) : new(WorkWords.HeadlineRun, null, parts);
    }

    static Dictionary<string, Words> Said(params (string Name, Words Part)[] parts) => parts.ToDictionary(p => p.Name, p => p.Part);

    /// <summary>How a question was answered: the outcome and who answered as catalogue words, with the words it was answered with only where <paramref name="said"/>
    /// (they are an agent's or a plugin's own, and no other row says them); one Daoris read rather than its answerer said is said by its reason.</summary>
    // An agent's answer that told no tier says so in words, never by a stored word: root, a job and a plugin have none to tell.
    static Text Answered(QuestionAnswer done, Func<string?, Words> who, bool said) => done.Reason is { } reason
        ? new(new Words(WorkWords.AnswerReason + reason, null, new Dictionary<string, Words> { ["outcome"] = done.Outcome.Worded(), ["by"] = who(done.By) }), null)
        : done.Tier is null && who(done.By).Key is var by && (by.StartsWith("actor.agent", StringComparison.Ordinal) || by.StartsWith("actor.holder", StringComparison.Ordinal))
            ? Ended(WorkWords.AnswerUntold, WorkWords.AnswerUntoldBare, done.Outcome, done.Words, done.By, who, said)
            : Ended(WorkWords.AnswerDetail, WorkWords.AnswerDetailBare, done.Outcome, done.Words, done.By, who, said);

    /// <summary>How an answer or a request ended: the outcome and who ended it, as catalogue words, and the words it was ended with only where <paramref name="said"/>
    /// says they are that actor's own (an agent's or a plugin's) and stand nowhere else; root's press and a unit's job say it by the outcome alone, so no English of Daoris's shows.</summary>
    static Text Ended(string key, string bare, Kernel.Outcome outcome, string words, string by, Func<string?, Words> who, bool said) =>
        new(new Words(said ? key : bare, said ? new Dictionary<string, string> { ["words"] = words } : null, new Dictionary<string, Words> { ["outcome"] = outcome.Worded(), ["by"] = who(by) }), null);

    /// <summary>Each request the bus opened for a question (kind `request`, about the question's session or landing, under its question's row), read from the bus, never re-derived:
    /// whom it asked; while open, who answers, then root and until when; once ended, the outcome and who ended it, and
    /// the words only where they are not the answer's (the answer's row or card says those). A request is a row while its question is (<see cref="Bounded"/>); the
    /// Decisions pane and the session's story show them. One whose question a session's agent asked (<paramref name="talk"/>) and had answered is of class `call`: the call
    /// the session wrote of it holds it, so where that call is no longer shown it is counted with it, not again.</summary>
    public static IReadOnlyList<Row> RequestRows(IReadOnlyList<QuestionState> questions, Func<string, RequestState?> request, Func<string?, Words> who, Func<string?, bool> own, Func<string?, bool> talk) =>
        [.. questions.SelectMany(q => (q.Requests ?? []).Select(request).OfType<RequestState>().Select(r => (Q: q, R: r))).Select(x =>
        {
            var (q, r) = x;
            var role = r.Asked.Answerer.StartsWith("role:", StringComparison.Ordinal) ? r.Asked.Answerer["role:".Length..].Split('@')[0] : null;
            var asked = Kernel.Actors.Worded(ActorKind.Agent, role);
            var answers = q.Request == r.Id && q.Holder is { } h ? Kernel.Actors.Worded(ActorKind.Agent, h.Role, agent: h.Agent) : asked;
            Text? waits = r.End is null ? new Text(new Words(WorkWords.WaitsRequest, null, new Dictionary<string, Words> { ["who"] = answers, ["next"] = Kernel.Actors.Worded(ActorKind.Root) }), null) : null;
            var byAnswer = q.Answer is not null && q.Request == r.Id;   // the request the answer ended
            Text? ended = r.End is { } end ? Ended(WorkWords.RequestEnded, WorkWords.RequestEndedBare, end.Outcome, end.Words, end.By, who, own(end.By) && !byAnswer) : null;
            var state = r.End?.Outcome switch { null => RowState.Waiting, Kernel.Outcome.Pass or Kernel.Outcome.Red => RowState.Done, Kernel.Outcome.Refused => RowState.Off, _ => RowState.Failed };
            return new Row($"request/{r.Id}", "request", q.Version * 2 + (r.End is null ? 0 : 1), new Text(new Words(WorkWords.RequestTitle, null, new Dictionary<string, Words> { ["who"] = asked }), null),
                ended, state, waits, r.Opened, r.End is null ? r.Asked.Deadline : null, [], new Evidence("read", r.End?.At ?? r.Opened, r.End?.Tier), [], Shape.Inline, q.Asked.Subject,
                Class: q.Answer is not null && talk(q.Asked.AskerActor) ? "call" : null);   // its end alone raises its version
        })];

}

