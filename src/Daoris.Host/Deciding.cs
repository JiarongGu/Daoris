using Daoris.Delivery;
using Daoris.Kernel;
using Daoris.Lines;
using Daoris.Work;

namespace Daoris.Host;

/// <summary>The gate's decision of a change by a caller that is not root (D401), written once for her tools and the window's set-up presses: the act (`configure` or `grant`) at the repository's place
/// (the machine for none), and for what writes the declaration (`daoris.json`, `daoris.lock`, whose commands Delivery runs) also a landing of those files. Root never asks. Null: go on; else why not.</summary>
static class Deciding
{
    internal static async Task<string?> ActAsync(IWork work, string act, string? repo, string what, string? plan, bool declares, Actor by, string? speaker, CancellationToken ct)
    {
        var who = by.Role == "assistant" ? "The Daoris assistant" : $"The {by.Role ?? "caller"}";
        var (at, id, agent) = (repo ?? "the machine", repo is null ? null : new RepoId(repo), by.Agent ?? by.Role ?? "caller");
        var evidence = what + (speaker is null ? "" : $"\nsaid by {speaker}") + (plan is null ? "" : "\n" + plan);
        var acted = await work.ActAsync(new ActAsk(act, id, $"{who} asks to change {(act == Acts.Grant ? "a rule" : "configuration")} at {at}: {what}", agent, RoleAsk.Within, evidence), by, ct);
        if (acted.Outcome == Outcome.Pass && declares)
            acted = await work.ActAsync(new ActAsk(Daoris.Access.Call.Land, id, $"{who} asks to change what {at} declares: {what}", agent, RoleAsk.Within, evidence) { Paths = [Declaration.File, "daoris.lock"] }, by, ct);
        return acted.Outcome == Outcome.Pass ? null : acted.Answered is { } no ? $"{no.Outcome}: {no.Words}" : "denied by a rule";
    }

    /// <summary>Who spoke, as a card's evidence names them.</summary>
    internal static string Speaker(Actor by) => by.Kind == ActorKind.Owner ? "the owner" : $"{by.Role ?? "an actor"} {by.Id}";
}
