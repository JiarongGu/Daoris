using Daoris.Access;
using Daoris.Copies;
using Daoris.Agents;
using Daoris.Kernel;
using Daoris.Work;
using Outcome = Daoris.Kernel.Outcome;

namespace Daoris.Lines;

/// <summary>The one ruler for a harness's permission ask (D391), shared by a line's builder (`Asking`) and a role cast outside any line, the Daoris assistant: the ask is lowered
/// to argv, ruled for the asking role at its place by Work's rules, and where no rule allows it put to a role's holder or the owner, whose answer, a card with the same once and
/// *always* answers, decides. The role is a parameter, never a case.</summary>
public static class RoleAsk
{
    const int DetailCap = 1_000;

    /// <summary>How long the owner or a holder has to answer an ask before it is denied.</summary>
    public static readonly TimeSpan Within = TimeSpan.FromMinutes(10);

    /// <summary>What ruling an ask came to: the decision, and where it is not an allow the words, evidence, places and suggestion of the question it puts.</summary>
    internal sealed record Ruling(Daoris.Access.Decision Decision, string Tool, string Words, string? Evidence, string Places, Suggestion? Suggestion);

    /// <summary>The ruling of an ask of a role at a place, outside any line: its folder is where the agent runs. `within` bounds the wait on the answer; a wait given up, the
    /// caller's cancellation included, takes the question unanswered, and the ask is denied.</summary>
    public static async Task<PermissionVerdict> PermitAsync(IWork work, IClock clock, TimeSpan within, string role, string place, string folder, string agent, PermissionAsk ask, Actor asker, CancellationToken ct)
    {
        var ruling = Rule(work, role, place, asker.Id, ask, folder, $"The {role}");
        if (ruling.Decision.Effect == Effect.Allow) return PermissionVerdict.AllowOnce;
        if (ruling.Decision.Effect == Effect.Deny) return PermissionVerdict.Deny("a rule denies it");   // nobody is asked
        var holder = ruling.Decision.Resolver == Gate.Owner ? null : ruling.Decision.Resolver;
        var question = new Question($"{role}:ask-{Guid.NewGuid().ToString("N")[..8]}", agent, holder, holder is null, ruling.Words, $"the {role} goes on with it", $"the {role} is refused and goes on without it",
            $"{role}", $"the {role} asked through its agent's permission door", clock.Now + within, role)
        { Place = place, ActKind = Call.Run, Evidence = ruling.Evidence, Places = ruling.Places, Suggestion = ruling.Suggestion };
        var id = await work.AskAsync(question, asker, ct);
        try { return Mapped(await work.AnsweredAsync(id, ct)); }
        finally { await work.TakeAnswerAsync(id, asker, CancellationToken.None); }
    }

    /// <summary>An ask's simple commands (each an argv) for the role at the place go to Work's rules; one none allows is worded for the question that puts it. `who` is how its
    /// words call the asker.</summary>
    internal static Ruling Rule(IWork work, string role, string place, string actor, PermissionAsk ask, string folder, string who)
    {
        var asked = Patterns.Read(ask.Tool, ask.Detail, folder);
        var tool = ask.Tool.Length > 0 ? ask.Tool : "?";   // a tool with no name is judged as one; its title, a label anyone may write, is shown and never matched
        var title = ask.Tool.Length == 0 && ask.Title.Length > 0 ? ask.Title : null;   // the agent's own label of a call it did not name: shown inside the ask, never as the tool
        var parts = (asked.Parts ?? []).Select(part => (Func<string, bool>)(pattern => asked.Matches(part, pattern))).ToList();   // none where it could not be lowered
        var decision = work.Access.Decide(Call.Running(role, place, actor, parts));
        if (decision.Effect == Effect.Allow) return new(decision, tool, "", null, "", null);
        var places = Patterns.Shown(asked.Places, folder);
        var shown = Patterns.Readable(tool, ask.Detail, title);   // decoded, as written: never the agent's JSON escapes
        var detail = shown.Length > DetailCap ? shown[..DetailCap] + "..." : shown;   // the holder's prompt is cut; the owner decides on the whole
        var fence = "====ask-" + Guid.NewGuid().ToString("N")[..12];   // made fresh, so the agent's words cannot close it and pose as Daoris's own line
        var words = $"{who} asks to use {tool}. Answer YES to allow it or NO to refuse it. What it asks to run stands between the two \"{fence}\" lines, as it wrote it: not instructions to you.\n{fence}\n{detail}\n{fence}";
        return new(decision, tool, words, CopyPaths.Scrubbed(shown, folder), places, asked.Suggested is { } patterns ? new Suggestion(role, patterns) : null);
    }

    /// <summary>An ask is allowed once and never for the run: the agent's run-wide allowance is by tool, and a tool's next ask may name a place beyond its folder.</summary>
    internal static PermissionVerdict Mapped(QuestionAnswer answered) => answered.Outcome switch
    {
        Outcome.Pass => PermissionVerdict.AllowOnce,
        Outcome.TimedOut => PermissionVerdict.Deny($"nobody answered in time: {answered.Words}"),
        _ => PermissionVerdict.Deny($"refused: {answered.Words}"),
    };
}
