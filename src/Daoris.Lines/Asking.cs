using Daoris.Agents;
using Daoris.Kernel;
using Daoris.Work;
using Outcome = Daoris.Kernel.Outcome;

namespace Daoris.Lines;

/// <summary>What a line asks of others: its builder's permission asks, judged by Work and put to a role's holder or the owner, and the
/// builder's own `ask` to a role. The wait is on Work's answers within the ask's deadline, never under the line's gate; a question to the
/// owner is a fact of the line while it stands, so its row says it needs them.</summary>
internal sealed class Asking(Lines owner, string line, Func<LineState> state, Action<LineFact> append, Func<string> copy)
{
    const int DetailCap = 1_000;

    LinesOptions Options => owner.Options;

    /// <summary>The verdict on one permission ask: inside the copy and known to the table it is allowed once; otherwise the judge reads the
    /// act. A pass is allowed once, a role's or the owner's answer decides, and no answer by the deadline denies with its reason. An ask is
    /// allowed once and never for the run: the agent's run-wide allowance is by tool, and a tool's next ask may name a place beyond the copy.</summary>
    public async Task<PermissionVerdict> PermitAsync(PermissionAsk ask, Actor asker, CancellationToken ct)
    {
        var classed = Acts.Classify(ask.Tool, ask.Detail, copy());
        if (classed.Kind is null) return PermissionVerdict.AllowOnce;
        var place = Options.Casting.PlaceOf(new RepoId(state().Started.Repo));
        var verdict = Options.Work.Judge(new Act(classed.Kind, place, $"line:{line}", classed.Paths));
        if (verdict.Class == Class.None) return PermissionVerdict.AllowOnce;
        var detail = ask.Detail.Length > DetailCap ? ask.Detail[..DetailCap] + "..." : ask.Detail;
        var words = $"Line {line}'s builder asks to use {ask.Tool}. Answer YES to allow it or NO to refuse it.\n{detail}";
        var (outcome, said) = await PutAsync(verdict.Class == Class.Role ? verdict.Role : null, classed.Kind, place, words, asker, ct);
        return outcome switch
        {
            Outcome.Pass => PermissionVerdict.AllowOnce,
            Outcome.TimedOut => PermissionVerdict.Deny($"nobody answered in time: {said}"),
            _ => PermissionVerdict.Deny($"refused: {said}"),
        };
    }

    /// <summary>The builder's `ask` to a role: the holder's words with YES or NO, or why no answer came.</summary>
    public async Task<string> AskRoleAsync(string role, string words, Actor asker, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(role) || string.IsNullOrWhiteSpace(words)) throw new ArgumentException("an ask names its role and its words");
        var place = Options.Casting.PlaceOf(new RepoId(state().Started.Repo));
        var (outcome, said) = await PutAsync(role, null, place, $"Line {line}'s builder asks: {words}", asker, ct);
        return outcome switch
        {
            Outcome.Pass => "YES: " + said,
            Outcome.Red or Outcome.Refused => "NO: " + said,   // a holder says NO as a red; the owner as a refusal
            Outcome.TimedOut => "no answer came by the deadline: " + said,
            _ => "the question could not be answered: " + said,
        };
    }

    /// <summary>Puts a question to the role's holder (or the owner when no role) and waits for its answer. It is asked as the part whose connection
    /// it came over; the actors of the line's parts made the work asked about, so none of their families answers it.</summary>
    async Task<(Outcome Outcome, string Words)> PutAsync(string? role, string? actKind, string place, string words, Actor askerActor, CancellationToken ct)
    {
        var s = state();
        var asker = $"line:{line}:ask-{Guid.NewGuid().ToString("N")[..8]}";   // each ask reads its own answers: one cursor is one reader's
        var agent = s.Parts.LastOrDefault()?.Agent ?? s.Started.Agent;
        var question = new Question(asker, agent, role, role is null, words, "the builder goes on with it", "the builder is refused and goes on without it",
            $"line/{line}", "the builder asked through its agent's permission door", owner.Clock.Now + Options.AskWithin, line)
        { Place = place, ActKind = actKind, AskerActor = askerActor.Id, Makers = [.. s.Parts.Select(p => p.Actor).OfType<string>()] };
        var id = await Options.Work.AskAsync(question, ct);
        if (role is null) append(new OwnerAsked(id.Value));
        try
        {
            await foreach (var answered in Options.Work.Answers(asker, ct))
                if (answered.Id == id) return (answered.Outcome, answered.Words);
        }
        finally { if (role is null) append(new OwnerAnswered(id.Value)); }
        ct.ThrowIfCancellationRequested();
        return (Outcome.Broken, "the answers ended");
    }
}
