using Daoris.Copies;
using Daoris.Agents;
using Daoris.Kernel;
using Daoris.Work;
using Daoris.Access;
using Outcome = Daoris.Kernel.Outcome;

namespace Daoris.Lines;

/// <summary>What a line asks of others: its builder's permission asks, ruled by Work's one ruler for commands and put to a role's holder or root, and the
/// builder's own `ask` to a role. The wait is on the question's answer, woken by its fact and ended by its deadline, never under the line's gate;
/// a question to root is a fact of the line while it stands, so its row says it needs them. An ask a rule allows writes no fact: it is counted by its tool, in
/// memory, one row a tool.</summary>
internal sealed class Asking(Lines lines, string line, Func<LineState> state, Action<LineFact> append, Func<string> copy, Action<string> hearPart)
{
    readonly Dictionary<string, (int Count, DateTimeOffset Last)> allowed = [];
    readonly CancellationTokenSource over = new();

    /// <summary>The line is over: each ask still waiting is withdrawn (its wait given up withdraws it unanswered) and none is put again.</summary>
    public void End() => over.Cancel();
    public bool Ended => over.IsCancellationRequested || state().Over;   // nothing more is asked of the supervisor or taken from the builder

    LinesOptions Options => lines.Options;

    /// <summary>The asks a rule allowed since this host began, by tool: how many and when the last came.</summary>
    public IReadOnlyList<(string Tool, int Count, DateTimeOffset Last)> Allowed
    {
        get { lock (allowed) return [.. allowed.Select(a => (a.Key, a.Value.Count, a.Value.Last))]; }
    }

    /// <summary>The verdict on one permission ask: its simple commands, each an argv (`Patterns`), for the builder's role at the line's place go to Work's one ruler, whose rules allow it,
    /// puts it to a role's holder or to root (none matching, root). A role's or root's answer decides (root's card offers a rule where one may name
    /// the ask), and no answer by the deadline denies with its reason. An ask is allowed once and never for the run: the agent's run-wide allowance is by tool, and a
    /// tool's next ask may name a place beyond the copy.</summary>
    public async Task<PermissionVerdict> PermitAsync(PermissionAsk ask, Actor asker, CancellationToken ct)
    {
        if (over.IsCancellationRequested || state().Over) return PermissionVerdict.Deny("the line is over: take up nothing more");
        using var bound = CancellationTokenSource.CreateLinkedTokenSource(ct, over.Token);
        try { return await RuledAsync(ask, asker, bound.Token); }
        catch (OperationCanceledException) when (over.IsCancellationRequested) { return PermissionVerdict.Deny("the line is over: take up nothing more"); }
    }

    async Task<PermissionVerdict> RuledAsync(PermissionAsk ask, Actor asker, CancellationToken ct)
    {
        var lowered = RoleAsk.Lower(_ => state().Started is { Standing: false } at ? new RepoId(at.Repo) : null,   // a standing line's asks sit at the machine, as no repository
             asker, ask, copy(), state().Started.Standing ? $"The Daoris {asker.Role}" : $"Line {line}'s builder", Agent, RoleAsk.Within);
        var acted = await Options.Work.ActAsync(Carded(lowered.Act), asker, ct);
        if (acted.Answered is not { } answered)   // no card: a rule decided
        {
            if (acted.Outcome == Outcome.Pass)
            {
                lock (allowed) allowed[lowered.Tool] = (allowed.GetValueOrDefault(lowered.Tool).Count + 1, lines.Clock.Now);
                lines.Changed();
            }
            else append(new Called(lowered.Tool, lowered.Act.Places!, Outcome.Refused, Reason: LinesWords.RefusedDenied, Opener: ask.Opener));   // nobody is asked
        }
        else append(new Called(lowered.Tool, lowered.Act.Places!, answered.Outcome, Own(answered), acted.Resolver is null ? "root" : $"role:{acted.Resolver}", answered.By, answered.Tier, answered.Requests, Opener: ask.Opener, Rule: answered.Rule));
        return RoleAsk.Mapped(acted);
    }

    string Agent => state() is var s && s.Parts.LastOrDefault()?.Agent is { } part ? part : s.Started.Agent;

    /// <summary>The act as this line's builder puts it: its question named by the line, and one to root a fact of the line while it stands (its row says it needs them). Its `replied` is written as the answer is known, whatever the wait came to, before anything the answer lets go on.</summary>
    ActAsk Carded(ActAsk ask)
    {
        string? rooted = null;
        return ask with
        {
            Label = $"session:{line}", Subject = line,
            OnAsked = (asked, root) => { if (root) { rooted = asked.Value; append(new Requested("grant", asked.Value, Request: asked.Request)); } },
            OnEnded = outcome => { if (rooted is not null) append(new Replied(rooted, outcome ?? Outcome.Refused)); },
        };
    }

    /// <summary>The builder's `ask` to a role: the holder's words with YES or NO, or why no answer came. An ask of the `panel` is one round of
    /// Work's brainstorm, its synthesis (or the list as it came, or why there is none) the words.</summary>
    public async Task<string> AskRoleAsync(string role, string words, Actor asker, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(role) || string.IsNullOrWhiteSpace(words)) throw new ArgumentException("an ask names its role and its words");
        var place = Options.PlaceOf(state().Started);
        if (role == "panel")
        {
            var round = await Options.Work.PanelAsync(Asked(role, place, $"Line {line}'s builder asks: {words}"), asker, ct);
            append(new Called("ask", words, round.Outcome, round.Said, By: round.By, Tier: round.Tier, Requests: round.Requests,
                Reason: round.Requests.Count == 0 ? LinesWords.RefusedNoPanel : null));   // a round nothing was asked in: no panel is cast here
            return round.Words;
        }
        var answered = await Options.Work.PutAsync(Asked(role, place, $"Line {line}'s builder asks: {words}"), asker, ct);
        append(new Called("ask", words, answered.Outcome, Own(answered), By: answered.By, Tier: answered.Tier, Requests: answered.Requests));
        return answered.Outcome switch   // what the builder reads; the row says the outcome in the reader's language
        {
            Outcome.Pass => "YES: " + answered.Words,
            Outcome.Red or Outcome.Refused => "NO: " + answered.Words,   // a holder says NO as a red; root as a refusal
            Outcome.TimedOut => "no answer came by the deadline: " + answered.Words,
            _ => "the question could not be answered: " + answered.Words,
        };
    }

    /// <summary>The builder's `ask_part`: work for another repository the home knows, closing no cycle, asked of Work's one path (<see cref="IWork.PartAsync"/>), which judges it as `ask.part`, opens the session
    /// of the line's own ask with its request and starts its line. This puts the question the judge names (<see cref="PutAsync"/>, its facts written around it) and returns at once: how it ended comes later as a
    /// word (the line waits on it, across a restart). The same part asked again is the one there is, started again and asked of nobody. Its call is written however it ends.</summary>
    public async Task<string> PartAsync(string repository, string title, string brief, Actor asker, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(repository) || string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(brief)) throw new ArgumentException("a part names its repository, its title and its brief");
        var (asked, repo) = ($"{repository}: {title}", new RepoId(repository));
        if (!Options.Known(repository)) { append(new Called("ask_part", asked, Outcome.Refused, Reason: LinesWords.RefusedUnknown)); return $"not asked: {repository} is not a repository this home knows"; }   // nothing was asked
        string? reason = null;
        QuestionAnswer? answered = null;
        Outcome? outcome = null;
        SessionId? part = null;
        var card = Carded(new ActAsk(Call.Part, repo, $"Line {line}'s builder asks {repository} for a part: {title}\n{brief}", Agent, RoleAsk.Within, CopyPaths.Scrubbed($"{repository}: {title}\n{brief}", copy())));
        try
        {
            var ask = new PartAsk(repo, title, brief) { From = new SessionId(line), Card = card };
            outcome = Outcome.Broken;   // a fault from here on, however it was allowed: the call is failed, never not run
            var parted = await Options.Work.PartAsync(ask, asker, ct);
            (part, outcome, answered) = (parted.Session, parted.Outcome, parted.Answered);
            if (part is null)   // nobody was asked, or the answer was no
            {
                if (answered is null) { reason = LinesWords.RefusedDenied; return "not asked: denied by a rule"; }
                return $"not asked: {outcome}: {answered.Words}";
            }
            return $"asked part {part.Value} of {repository}; its line starts, and how it ended comes to you as a word";
        }
        catch (WorkRefusedException e) when (e.Reason.Key == WorkRefusedException.Cycle)
        {
            (outcome, reason) = (Outcome.Refused, repository == state().Started.Repo ? LinesWords.RefusedOwn : LinesWords.RefusedCycle);   // the first of the chain is its own
            return repository == state().Started.Repo ? $"not asked: {repository} is this line's own repository: its work is yours" : "not asked: " + e.Message;
        }
        finally
        {
            append(new Called("ask_part", asked, outcome, answered is null ? null : Own(answered), By: answered?.By, Tier: answered?.Tier, Requests: answered?.Requests, Reason: reason));
            if (outcome == Outcome.Pass && part is not null) hearPart(part.Value);
        }
    }

    /// <summary>The answer's words where they are its answerer's own (an agent's or a plugin's, and not Daoris's reading of them); root's press and a unit's job
    /// are said by the outcome alone.</summary>
    string? Own(QuestionAnswer answered) => answered.Reason is null && Options.Actors.Get(answered.By)?.Speaks == true ? answered.Words : null;

    /// <summary>A question of the line's builder to a role or (no role) root: each ask its own, asked from the line's place and by its deadline; the
    /// asking part serves the line's session, which made the work asked about, so no actor of that session answers it. What it asked to run (evidence) and the places it names
    /// are root's card's, which says the rest in the catalogue's words; the words are the holder's.</summary>
    Question Asked(string role, string place, string words)
    {
        var asker = $"session:{line}:ask-{Guid.NewGuid().ToString("N")[..8]}";   // each ask is its own question
        return new Question(asker, Agent, role, false, words, "the builder goes on with it", "the builder is refused and goes on without it",
            $"line/{line}", "the builder asked through its agent's own door", lines.Clock.Now + RoleAsk.Within, line)
        { Place = place, Principal = CastRoles.Builder };
    }

    Actor? supervisor;
    Actor Supervisor => supervisor ??= Options.Actors.Mint(ActorKind.Job, null, new ActorScope("lines", Session: line));   // the line's own, minted once

    /// <summary>The line asks its supervisor, at the place of its repository: Work's question, never answered by a session that made the line's work. Null where none is seated:
    /// the line says so at once and puts nothing to Work. About is its own question's name, the same one while it waits.</summary>
    public async Task<Asked?> SupervisorAsync(string words, string about, CancellationToken ct)
    {
        var started = state().Started;
        if (Options.SeatOf("supervisor", started) is null) return null;
        var question = new Question($"session:{line}", "none", "supervisor", false, $"{CastRoles.Builder}: {words}", "", "", "", "", lines.Clock.Now + TimeSpan.FromDays(1), $"{line}/{about}")
        { Place = Options.PlaceOf(started) };
        return await Options.Work.AskAsync(question, Supervisor, ct);
    }

    /// <summary>A builder's word for its supervisor (its `say`), each its own question and asked whoever holds the role: one nobody holds waits vacant until its exit, root, whose
    /// card it then is. Work sets its deadline a day past the vacancy's exit.</summary>
    public Task<Asked> TellAsync(string words, CancellationToken ct)
    {
        var started = state().Started;
        var question = new Question($"session:{line}", "none", "supervisor", false, $"{CastRoles.Builder}: {words}", "the builder is told you agree and goes on",
            "the builder is told you do not, and waits for your word in its line", $"line/{line}", "", lines.Clock.Now + TimeSpan.FromDays(1), $"{line}/say-{Guid.NewGuid().ToString("N")[..8]}")
        { Place = Options.PlaceOf(started), ActKind = Question.Say, Evidence = words };
        return Options.Work.AskAsync(question, Supervisor, ct);
    }

    public Task<QuestionAnswer> HeardAsync(Asked asked, CancellationToken ct) => Options.Work.HeardAsync(asked, ct);

    public Task WithdrawAsync(Asked asked, CancellationToken ct) => Options.Work.WithdrawAsync(asked, Supervisor, ct);
}
