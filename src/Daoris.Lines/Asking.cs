using Daoris.Agents;
using Daoris.Kernel;
using Daoris.Work;
using Outcome = Daoris.Kernel.Outcome;

namespace Daoris.Lines;

/// <summary>What a line asks of others: its builder's permission asks, judged by Work and put to a role's holder or the owner, and the
/// builder's own `ask` to a role. The wait is on the question's answer, woken by its fact and ended by its deadline, never under the line's gate;
/// a question to the owner is a fact of the line while it stands, so its row says it needs them. An ask the policy allows writes no fact: it is counted
/// by its kind, in memory, one row a kind.</summary>
internal sealed class Asking(Lines owner, string line, Func<LineState> state, Action<LineFact> append, Func<string> copy)
{
    const int DetailCap = 1_000;

    readonly Dictionary<string, (int Count, DateTimeOffset Last)> allowed = [];

    LinesOptions Options => owner.Options;

    /// <summary>The asks the policy allowed since this host began, by kind: how many and when the last came.</summary>
    public IReadOnlyList<(string Kind, int Count, DateTimeOffset Last)> Allowed
    {
        get { lock (allowed) return [.. allowed.Select(a => (a.Key, a.Value.Count, a.Value.Last))]; }
    }

    /// <summary>The verdict on one permission ask: inside the copy and known to the table it is allowed once; otherwise the judge reads the
    /// act. A pass is allowed once, a role's or the owner's answer decides, and no answer by the deadline denies with its reason. An ask is
    /// allowed once and never for the run: the agent's run-wide allowance is by tool, and a tool's next ask may name a place beyond the copy.</summary>
    public async Task<PermissionVerdict> PermitAsync(PermissionAsk ask, Actor asker, CancellationToken ct)
    {
        var classed = Acts.Classify(ask.Tool, ask.Detail, copy());
        if (classed.Kind is null) return PermissionVerdict.AllowOnce;
        var place = Options.Casting.PlaceOf(new RepoId(state().Started.Repo));
        var verdict = Options.Work.Judge(new Act(classed.Kind, place, $"line:{line}", classed.Paths));
        if (verdict.Class == Class.None)
        {
            lock (allowed) allowed[classed.Kind] = (allowed.GetValueOrDefault(classed.Kind).Count + 1, owner.Clock.Now);
            owner.Changed();
            return PermissionVerdict.AllowOnce;
        }
        var detail = ask.Detail.Length > DetailCap ? ask.Detail[..DetailCap] + "..." : ask.Detail;
        var words = $"Line {line}'s builder asks to use {ask.Tool}. Answer YES to allow it or NO to refuse it.\n{detail}";
        var answered = await PutAsync(verdict.Class == Class.Role ? verdict.Role : null, classed.Kind, place, words, asker, ct);
        append(new Called(classed.Kind, Acts.Shown(classed.Paths, copy()), answered.Outcome, Own(answered), verdict.Class == Class.Role ? $"role:{verdict.Role}" : "owner",
            answered.By, answered.Tier, answered.Requests));
        return answered.Outcome switch
        {
            Outcome.Pass => PermissionVerdict.AllowOnce,
            Outcome.TimedOut => PermissionVerdict.Deny($"nobody answered in time: {answered.Words}"),
            _ => PermissionVerdict.Deny($"refused: {answered.Words}"),
        };
    }

    /// <summary>The builder's `ask` to a role: the holder's words with YES or NO, or why no answer came.</summary>
    public async Task<string> AskRoleAsync(string role, string words, Actor asker, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(role) || string.IsNullOrWhiteSpace(words)) throw new ArgumentException("an ask names its role and its words");
        var place = Options.Casting.PlaceOf(new RepoId(state().Started.Repo));
        var answered = await PutAsync(role, null, place, $"Line {line}'s builder asks: {words}", asker, ct);
        append(new Called("ask", words, answered.Outcome, Own(answered), By: answered.By, Tier: answered.Tier, Requests: answered.Requests));
        return answered.Outcome switch   // what the builder reads; the row says the outcome in the reader's language
        {
            Outcome.Pass => "YES: " + answered.Words,
            Outcome.Red or Outcome.Refused => "NO: " + answered.Words,   // a holder says NO as a red; the owner as a refusal
            Outcome.TimedOut => "no answer came by the deadline: " + answered.Words,
            _ => "the question could not be answered: " + answered.Words,
        };
    }

    /// <summary>The answer's words where they are its answerer's own (an agent's or a plugin's); the owner's press and a unit's job are said by the outcome alone.</summary>
    string? Own(QuestionAnswer answered) => Options.Actors.Get(answered.By)?.Kind is ActorKind.Agent or ActorKind.Plugin ? answered.Words : null;

    /// <summary>Puts a question to the role's holder (or the owner when no role), waits for its answer and takes it. It is asked as the part whose connection
    /// it came over; the actors of the line's parts made the work asked about, so none of their families answers it.</summary>
    async Task<QuestionAnswer> PutAsync(string? role, string? actKind, string place, string words, Actor askerActor, CancellationToken ct)
    {
        var s = state();
        var asker = $"line:{line}:ask-{Guid.NewGuid().ToString("N")[..8]}";   // each ask is its own question
        var agent = s.Parts.LastOrDefault()?.Agent ?? s.Started.Agent;
        var question = new Question(asker, agent, role, role is null, words, "the builder goes on with it", "the builder is refused and goes on without it",
            $"line/{line}", "the builder asked through its agent's permission door", owner.Clock.Now + Options.AskWithin, line)
        { Place = place, ActKind = actKind, Makers = [.. s.Parts.Select(p => p.Actor).OfType<string>()] };
        var id = await Options.Work.AskAsync(question, askerActor, ct);
        if (role is null) append(new OwnerAsked(id.Value));
        try
        {
            var answered = await Options.Work.AnsweredAsync(id, ct);
            await Options.Work.TakeAnswerAsync(id, askerActor, ct);
            return answered;
        }
        finally { if (role is null) append(new OwnerAnswered(id.Value)); }
    }
}
