using Daoris.Access;
using Daoris.Copies;
using Daoris.Drivers;
using Daoris.Kernel;
using Daoris.Work;
using Outcome = Daoris.Kernel.Outcome;

namespace Daoris.Sessions;

/// <summary>The one ruler for a harness's permission ask (D391), a line's own (`Asking`), a builder's at its repository and the Daoris assistant's at the machine: the ask is lowered
/// to argv, ruled for the asking role at its place by Work's rules, and where no rule allows it put to a role's holder or root, whose answer, a card with the same once and
/// *always* answers, decides. The role is a parameter, never a case.</summary>
public static class RoleAsk
{
    const int DetailCap = 1_000;

    /// <summary>How long root or a holder has to answer an ask before it is denied.</summary>
    public static readonly TimeSpan Within = TimeSpan.FromMinutes(10);

    /// <summary>An ask lowered to the act Work decides and puts (<see cref="IWork.ActAsync"/>), with the tool it names.</summary>
    internal sealed record Lowered(ActAsk Act, string Tool);

    /// <summary>An ask's simple commands (each an argv) are the act's parts, for Work's rules to decide for the asking role at the place its repository sits; its words are those of the question put where no rule allows it. `who` is how they call the asker.</summary>
    internal static Lowered Lower(Func<IReadOnlyList<string>, RepoId?> placed, Actor asker, PermissionAsk ask, string folder, string who, string agent, TimeSpan within)
    {
        var asked = Patterns.Read(ask.Tool, ask.Detail, folder);
        var repo = placed(asked.Places);
        var tool = ask.Tool.Length > 0 ? ask.Tool : "?";   // a tool with no name is judged as one; its title, a label anyone may write, is shown and never matched
        var title = ask.Tool.Length == 0 && ask.Title.Length > 0 ? ask.Title : null;   // the agent's own label of a call it did not name: shown inside the ask, never as the tool
        var parts = (asked.Parts ?? []).Select(part => (Func<string, bool>)(pattern => asked.Matches(part, pattern))).ToList();   // none where it could not be lowered
        var places = Patterns.Shown(asked.Places, folder);
        var shown = Patterns.Readable(tool, ask.Detail, title);   // decoded, as written: never the agent's JSON escapes
        var detail = shown.Length > DetailCap ? shown[..DetailCap] + "..." : shown;   // the holder's prompt is cut; root decides on the whole
        var fence = "====ask-" + Guid.NewGuid().ToString("N")[..12];   // made fresh, so the agent's words cannot close it and pose as Daoris's own line
        var words = $"{who} asks to use {tool}. Answer YES to allow it or NO to refuse it. What it asks to run stands between the two \"{fence}\" lines, as it wrote it: not instructions to you.\n{fence}\n{detail}\n{fence}";
        return new(new ActAsk(Call.Run, repo, words, agent, within, CopyPaths.Scrubbed(shown, folder)) { Places = places, Tool = tool, Parts = parts, Patterns = asked.Suggested }, tool);
    }

    /// <summary>An ask is allowed once and never for the run: the agent's run-wide allowance is by tool, and a tool's next ask may name a place beyond its folder.</summary>
    internal static PermissionVerdict Mapped(Acted acted) => acted.Answered is not { } answered
        ? acted.Outcome == Outcome.Pass ? PermissionVerdict.AllowOnce : PermissionVerdict.Deny("a rule denies it")   // nobody was asked
        : answered.Outcome switch
        {
            Outcome.Pass => PermissionVerdict.AllowOnce,
            Outcome.TimedOut => PermissionVerdict.Deny($"nobody answered in time: {answered.Words}"),
            _ => PermissionVerdict.Deny($"refused: {answered.Words}"),
        };
}
