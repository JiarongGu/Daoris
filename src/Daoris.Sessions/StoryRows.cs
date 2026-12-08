using System.Globalization;
using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Sessions;

/// <summary>A session's story as rows (kind `story`, id `story/&lt;session&gt;/&lt;n&gt;`, `n` the fact's place in the log, so an id never moves): one row for each fact root
/// reads, at the moment the fact was written, Idle (nothing in a story is waited on). Which stand under a session and in what order is the window's to choose.</summary>
internal static class StoryRows
{
    public const string StoryKind = "story";
    /// <summary>The most characters of a saying a row holds; the fact keeps the whole. A last message stands as its turn kept it.</summary>
    public const int Cap = 2000;
    /// <summary>How many of a standing session's messages stand as rows, the newest; its row counts those before them (a conversation has no end, so its story is not all drawn).</summary>
    public const int SpokeShown = 200;

    public static IEnumerable<Row> Of(string session, string sessionTitle, IReadOnlyList<(DateTimeOffset At, SessionFact Fact)> facts, Func<string?, Words> who, IReadOnlyList<PartView>? parts = null)
    {
        var agents = (parts ?? []).ToDictionary(p => p.Id, p => p.Agent);   // a part opened before the newest messages is named by the session's fold
        var tiers = new Dictionary<int, string>();
        var standing = facts.Count > 0 && facts[0].Fact is Started { Standing: true };
        var from = standing ? Window(facts) : 0;   // a conversation has no end: its story is built from the newest messages on, never from its first fact
        var next = new Dictionary<int, string>();   // a message's tier is the one its turn's end reported, which follows it
        var ran = new string?[facts.Count];
        for (var n = facts.Count - 1; n >= from; n--)
            if (facts[n].Fact is PartTier { Ran: not null } t) next[t.Part] = t.Ran;
            else if (facts[n].Fact is TurnEnded ended) next.Remove(ended.Part);   // a message after a part's last turn end was cut: no tier was reported for it
            else if (facts[n].Fact is Spoke s) ran[n] = next.GetValueOrDefault(s.Part);
        var newest = -1;   // the turn root reads whole; the earlier ones are one line each
        for (var n = facts.Count - 1; n >= from && newest < 0; n--) if (facts[n].Fact is TurnEnded) newest = n;
        // A word stands as it is now: taken back, it says so and never what it would have said; changed, it says what was told.
        var (taken, now) = (new HashSet<int>(), new Dictionary<int, string>());
        for (var n = from; n < facts.Count; n++)
            if (facts[n].Fact is Withdrawn w) taken.Add(w.Word);
            else if (facts[n].Fact is Reworded r) now[r.Word] = r.Words;
        for (var i = from; i < facts.Count; i++)
        {
            var (at, fact) = facts[i];
            if (standing && fact is TurnEnded or Started) continue;   // a standing session's messages are its story: the turn's end only repeats the last, and its start is no step of it
            if (fact is PartOpened opened) agents[opened.Part] = opened.Agent;
            else if (fact is PartTier { Ran: not null } tier) tiers[tier.Part] = tier.Ran;
            if (fact is Said said && taken.Contains(said.Word)) fact = new TakenBack();
            else if (fact is Said changed && now.TryGetValue(changed.Word, out var words)) fact = changed with { Words = words };
            var (title, detail) = Entry(session, sessionTitle, fact, who);
            if (title is null) continue;
            // An agent's words (or any other speaker's) name who spoke and the tier that ran; root's are root's; the rest of the story is steps and short lines.
            var turn = fact as TurnEnded;
            var shape = fact switch { Said s0 => SessionManagerOptions.Own(s0.By) ? Shape.SaidAgent : Shape.SaidTo, TurnEnded or Spoke => Shape.SaidAgent, _ => Shape.Rule };
            if (fact is Said { By: "lines", Key: { } nudge })
            {
                // Daoris's nudge is one line in the reader's language that says what it reminded the builder of, opening to the words it was told, as written.
                var told = $"said/{session}/{i.ToString("D6", CultureInfo.InvariantCulture)}";
                yield return new Row($"story/{session}/{i.ToString("D6", CultureInfo.InvariantCulture)}", StoryKind, 0, Say("lines.story." + nudge.Split('/')[0]), null, RowState.Idle, null, at, null, [], new Evidence("said", at, null), [told], Shape.Fold, Class: Class(fact));
                yield return new Row(told, StoryKind, 0, title, detail, RowState.Idle, null, at, null, [], new Evidence("said", at, null), [], Shape.SaidAgent);
                continue;
            }
            if (((fact as TurnEnded)?.Part ?? (fact as Spoke)?.Part) is { } spoken && agents.TryGetValue(spoken, out var agent)) detail = Text.Of(SessionManagerWords.PartName, new Dictionary<string, string> { ["agent"] = agent, ["part"] = spoken.ToString(System.Globalization.CultureInfo.InvariantCulture) });
            var number = i.ToString("D6", CultureInfo.InvariantCulture);
            var evidence = new Evidence("read", at, turn is not null ? tiers.GetValueOrDefault(turn.Part) : fact is Spoke spoke ? ran[i] : null);
            if (turn is not null && i != newest)
            {
                // An ended turn is one line that opens to what the agent said; a failure, root's words, a closing word, an outside effect and a part's boundary are never folded.
                var inside = $"said/{session}/{number}";
                yield return new Row($"story/{session}/{number}", StoryKind, 0, Text.Written(FirstLine(turn.Last)), detail, RowState.Idle, null, at, null, [], evidence, [inside], Shape.Fold, Class: Class(fact));
                yield return new Row(inside, StoryKind, 0, title, detail, RowState.Idle, null, at, null, [], evidence, [], Shape.SaidAgent);
                continue;
            }
            yield return new Row($"story/{session}/{number}", StoryKind, 0, title, detail, RowState.Idle, null, at, null, [], evidence, [], shape, Class: Class(fact));
        }
    }

    /// <summary>The newest <paramref name="count"/> facts of a kind, oldest first, found from the end of the log: a long conversation's calls are not looked for from its first fact.</summary>
    static IEnumerable<(DateTimeOffset At, T Fact, int n)> Newest<T>(IReadOnlyList<(DateTimeOffset At, SessionFact Fact)> facts, int count) where T : SessionFact
    {
        var found = new List<(DateTimeOffset, T, int)>();
        for (var n = facts.Count - 1; n >= 0 && found.Count < count; n--) if (facts[n].Fact is T fact) found.Add((facts[n].At, fact, n));
        found.Reverse();
        return found;
    }

    /// <summary>How many of a session's calls stand as rows, the newest; its row counts those before them.</summary>
    public const int CallsShown = 50;

    /// <summary>The calls Daoris served the session's builder (kind `call`, the Decisions pane, id `call/&lt;session&gt;/&lt;n&gt;`, its newest <see cref="CallsShown"/>): a
    /// tool (class `tool`) with the words it was given, or a permission ask (class `permission`) as its tool, the places it names and the ruler's verdict; and how it
    /// was answered and by whom. The requests its question opened stand under it, and where its answer made a rule that still stands, *See the rule* (`call/&lt;session&gt;/&lt;n&gt;/rule`), which opens
    /// Permissions at that rule. The asks a rule allowed are one counted row a tool (class `allowed`).</summary>
    public static IEnumerable<Row> Calls(string session, IReadOnlyList<(DateTimeOffset At, SessionFact Fact)> facts, Func<string?, Words> who, IReadOnlyList<(string Tool, int Count, DateTimeOffset Last)> allowed, IReadOnlySet<string> standing) =>
        Newest<Called>(facts, CallsShown).Select(c => (c.At, Call: (Called?)c.Fact, c.n)).SelectMany(c =>
        {
            var call = c.Call!;
            var title = call.Verdict is not { } verdict ? Say(SessionManagerWords.CallTool, ("tool", call.Tool), ("words", FirstLine(call.Asked)))
                : new Text(new Words(call.Asked.Length == 0 ? SessionManagerWords.CallPermissionBare : SessionManagerWords.CallPermission, new Dictionary<string, string> { ["tool"] = call.Tool, ["paths"] = FirstLine(call.Asked) },
                    new Dictionary<string, Words> { ["verdict"] = verdict.StartsWith("role:", StringComparison.Ordinal) ? new Words(SessionManagerWords.VerdictRole, null, new Dictionary<string, Words> { ["role"] = Wording.Role(verdict[5..]) }) : new Words(SessionManagerWords.VerdictRoot) }), null);
            var own = call.Verdict is null && OwnTools.Names.Contains(call.Tool);
            var detail = call.Reason is { } reason ? Say(reason)   // refused by Daoris with nobody asked
                : call.Why is { } why ? new Text(why, null)   // refused by the copy, in its own words
                : own && call.Outcome is { } ran ? new Text(new Words(call.Words is null ? SessionManagerWords.CallRanBare : SessionManagerWords.CallRan, call.Words is { } output ? new Dictionary<string, string> { ["words"] = output } : null,
                    new Dictionary<string, Words> { ["outcome"] = ran.Worded() }), null)   // its output as rows show it, folded
                : call.Tool == "say" && call.Verdict is null ? Say(SessionManagerWords.CallTold)
                : call.Outcome is { } o ? new Text(new Words(call.Words is null ? SessionManagerWords.CallAnsweredBare : SessionManagerWords.CallAnswered, call.Words is { } w ? new Dictionary<string, string> { ["words"] = FirstLine(w) } : null,
                    new Dictionary<string, Words> { ["outcome"] = o.Worded(), ["by"] = who(call.By) }), null) : null;   // words only where they were the answerer's own
            var state = call.Reason is not null || call.Why is not null ? RowState.Failed   // a NO to an ask is its answer; to a permission, a denial; an own tool's red, a failure
                : call.Outcome switch { Outcome.Pass => RowState.Done, null => RowState.Off, Outcome.Red or Outcome.Refused when call.Verdict is null && !own => RowState.Done, _ => RowState.Failed };
            var id = $"call/{session}/{c.n.ToString("D6", CultureInfo.InvariantCulture)}";
            var rule = call.Rule is { } made && standing.Contains(made) ? new Row($"{id}/rule", "fact", 0, Text.Of(Wording.SeeRule), null, RowState.Idle, null, c.At, null, [], new Evidence("said", c.At, null), [], Shape.Fact, made, "settings/risk", Class: "rule") : null;
            return new[] { new Row(id, "call", 0, title, detail, state, null, c.At, null, [], new Evidence("said", c.At, call.Tier),
                [.. (call.Requests ?? []).Select(r => $"request/{r}"), .. rule is null ? [] : new[] { rule.Id }], Shape.Inline, session, Class: call.Verdict is null ? "tool" : "permission"), rule }.OfType<Row>();
        }).Concat(allowed.Select(a => new Row($"call/{session}/allowed/{a.Tool}", "call", 0, new Text(new Words(SessionManagerWords.CallAllowed, new Dictionary<string, string> { ["count"] = a.Count.ToString(CultureInfo.InvariantCulture), ["tool"] = a.Tool }), null),
            null, RowState.Done, null, a.Last, null, [], new Evidence("measured", a.Last, null), [], Shape.Inline, session, Class: "allowed")));

    /// <summary>How many of a standing session's messages and words the story window leaves out, which its row counts.</summary>
    public static long Earlier(IReadOnlyList<(DateTimeOffset At, SessionFact Fact)> facts)
    {
        if (facts.Count == 0 || facts[0].Fact is not Started { Standing: true }) return 0;
        long left = 0;
        for (int i = 0, from = Window(facts); i < from; i++) if (facts[i].Fact is Spoke or Said) left++;
        return left;
    }

    /// <summary>Where a standing session's story is built from: its <see cref="SpokeShown"/>th newest message, or its start.</summary>
    static int Window(IReadOnlyList<(DateTimeOffset At, SessionFact Fact)> facts)
    {
        var seen = 0;
        for (var n = facts.Count - 1; n >= 0; n--) if (facts[n].Fact is Spoke && ++seen == SpokeShown) return n;
        return 0;
    }

    static (Text? Title, Text? Detail) Entry(string session, string sessionTitle, SessionFact fact, Func<string?, Words> who) => fact switch
    {
        Started => (Say(SessionManagerWords.StoryStarted, ("title", sessionTitle)), null),
        PartOpened p => (Say(SessionManagerWords.StoryPartOpened, ("agent", p.Agent), ("account", p.Account)), null),
        PartNoted n => (Say(n.Key), null),   // the agent transport's own catalogue word
        // A red Delivery relays: what is red in words (a check by its name, and that the line's declaration runs it where the candidate moved it), its output under it
        // as written; where the rest of it is in a file, an ellipsis (the file is the builder's alone).
        Said { By: "delivery", Red: Daoris.Delivery.Delivery.RootStop } => (Say(SessionManagerWords.StoryRedStopped), null),   // root's own press: the catalogue's words, no English of Daoris's
        Said { By: "delivery", Red: { } red } s => (Text.Written(Cut((s.Words.StartsWith(red + IsRed, StringComparison.Ordinal) ? s.Words[(red.Length + IsRed.Length)..] : s.Words).Replace(CheckMoved, "", StringComparison.Ordinal) + (s.Rest is null ? "" : "…"))),
            red switch { _ when s.Key?.EndsWith(":review", StringComparison.Ordinal) == true => Say(SessionManagerWords.StoryRedReview, ("review", red)), "conflict" => Say(SessionManagerWords.StoryRedConflict), "route" => Say(SessionManagerWords.StoryRedRoute),
                _ => Say(s.Key?.EndsWith(":moved", StringComparison.Ordinal) == true ? SessionManagerWords.StoryRedCheckMoved : SessionManagerWords.StoryRedCheck, ("check", red)) }),
        Said s => (Text.Written(Cut(s.Words)), s.By switch { "lines" => Say(SessionManagerWords.StorySaidLines), _ => new Text(new Words(s.Place is null ? SessionManagerWords.StorySaid : SessionManagerWords.StorySaidAt, null, s.Place is null ? new Dictionary<string, Words> { ["by"] = who(s.By) } : new Dictionary<string, Words> { ["by"] = who(s.By), ["place"] = PlaceWords(s.Place) }), null) }),
        TurnEnded t => (Text.Written(t.Rest is null ? t.Last : t.Last + "…"), Say(SessionManagerWords.StoryTurn, ("part", t.Part.ToString(CultureInfo.InvariantCulture)))),   // whole, as its turn kept it
        PartEnded e => (new Text(new Words(SessionManagerWords.StoryPartEnded, new Dictionary<string, string> { ["part"] = e.Part.ToString(CultureInfo.InvariantCulture) }, new Dictionary<string, Words> { ["how"] = SessionManagerWords.Ended(e.How) }), null), null),
        Submitted s => (Say(SessionManagerWords.StorySubmitted, ("commit", Short(s.Commit))), Text.Written(s.Commit)),   // a rule says the short commit; its detail keeps the whole
        Stopped { By: not null } => (Say(SessionManagerWords.StoryUnchanged), null),
        Stopped { Said.Key: SessionManagerWords.StoppedBy } s => (new Text(s.Said, null), null),   // who stopped it says it whole: the actor's own wording is one level too deep to stand in a part
        Stopped s => (s.Said is { } why ? new Text(new Words(SessionManagerWords.StoryStopped, null, new Dictionary<string, Words> { ["why"] = why }), null) : Say(SessionManagerWords.StoryStopped, ("why", s.Reason)), null),   // a landing's stop in its own words
        LandedOn l => (Say(SessionManagerWords.StoryLanded, ("tip", Short(l.Tip))), Text.Written(l.Tip)),
        Closed c => (Say(SessionManagerWords.StoryClosed, ("tip", Short(c.Tip))), Text.Written(c.Tip)),
        Spoke s => (Text.Written(s.Rest is null ? s.Text : s.Text + "…"), Say(SessionManagerWords.StoryTurn, ("part", s.Part.ToString(CultureInfo.InvariantCulture)))),
        TurnStopped => (Say(SessionManagerWords.StoryTurnStopped), null),
        Finishing => (Say(SessionManagerWords.StoryFinishing), null),
        TakenBack => (Say(SessionManagerWords.StoryTakenBack), null),
        _ => (null, null),
    };

    /// <summary>What joins a requirement's name to its findings in the word Delivery's red is relayed to the builder in.</summary>
    public const string IsRed = " is red: ";

    /// <summary>What the builder is told after a red of a check its candidate moved; the story says it in the catalogue's words (`lines.story.red.check-moved`) instead.</summary>
    public const string CheckMoved = "\n\nThe check runs as the line declares it; your change to it in daoris.json takes effect only once root moves it on the line.";

    /// <summary>A word root took back, as its story entry stands in for it.</summary>
    sealed record TakenBack : SessionFact;

    /// <summary>What a story entry is among its kind, which the window counts by: root's words and acts, an agent's turn, a part's boundary, an outside effect, a failure, or a closing word.</summary>
    static string? Class(SessionFact fact) => fact switch
    {
        Said s => SessionManagerOptions.Own(s.By) ? "said" : "told",
        TurnStopped or Finishing or TakenBack => "told",
        TurnEnded => "turn",
        Spoke => "message",
        PartOpened or PartEnded { How: "Done" or "Cancelled" } => "part",
        PartEnded or Stopped => "failure",
        Submitted => "effect",
        LandedOn or Closed => "close",
        Started => "start",
        _ => null,
    };

    static string Short(string commit) => commit[..Math.Min(7, commit.Length)];

    static string FirstLine(string text)
    {
        var line = text.Split('\n')[0].Trim();
        return line.Length <= 120 ? line : line[..(char.IsHighSurrogate(line[119]) ? 119 : 120)] + "…";
    }

    internal static string Cut(string text) => text.Length <= Cap ? text : string.Concat(text.AsSpan(0, char.IsHighSurrogate(text[Cap - 1]) ? Cap - 1 : Cap), "…");   // never inside a surrogate pair

    /// <summary>The window's place root was looking at, in the words the window already has for it (`views.place.*`, the places Views stamps): a repository's by its name, the rest by their kind.
    /// `Wording.Place` words a permission's place (a folder or the machine), which a window route is not.</summary>
    static Words PlaceWords(string place) => place.Split('/', 2) switch
    {
        ["repository", var name] => new Words("views.place.repository", new Dictionary<string, string> { ["name"] = name }),
        ["session", _] => new Words("views.place.session"),
        ["settings", ..] => new Words("views.place.settings"),
        _ => new Words("views.place.home"),
    };

    static Text Say(string key, params (string, string)[] args) => Text.Of(key, args.ToDictionary(a => a.Item1, a => a.Item2));
}
