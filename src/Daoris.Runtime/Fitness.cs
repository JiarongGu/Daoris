using Daoris.Configuration;
using Daoris.Runtime.Protocol;

namespace Daoris.Runtime;

/// <summary>Whether a cast's driver can carry a session as its role is set: the one judgement behind a start, a move, the choice of a reader, the offer
/// of hand_over and the preview (note 80). It knows a driver by its card alone. A role's rule on a class of the provider's own acts is kept or the cast is
/// passed over, never run with the rule dropped.</summary>
static class Fitness
{
    internal static string Name(Cast cast) => cast.Provider is not { } provider ? "the cast" : cast.Model is null ? provider : $"{provider}/{cast.Model}";

    /// <summary>What stands in the way, its sentence following the cast's name, or none.</summary>
    internal static Unfit? Of(Cast cast, Card? card, OwnRules own, bool readOnly = false)
    {
        Unfit No(Obstacle obstacle, string why, ActClass? act = null) => new(cast, obstacle, why, act);
        if (string.IsNullOrWhiteSpace(cast.Provider)) return No(Obstacle.Provider, "names no provider");
        if (card is null) return No(Obstacle.Driver, "has no driver here");
        if (card.Resolve(cast.Model) is null)
            return string.IsNullOrWhiteSpace(cast.Model) ? No(Obstacle.ModelName, "names no model, and its driver has no default")
                : No(Obstacle.Model, "is not a model its driver offers");
        if (readOnly && card.ReadOnly.IsEmpty) return No(Obstacle.ReadOnly, "cannot run read-only");
        foreach (var of in readOnly ? card.ReadOnly : OwnRules.Classes)
            switch (own[of], card.Own.GetValueOrDefault(of, Hold.Loose))
            {
                case (Cell.Ask, Hold.Loose or Hold.Omits): return No(Obstacle.Ask, $"cannot wait for an answer before {Act(of)}", of);
                case (Cell.Refused, Hold.Loose): return No(Obstacle.Refuse, $"cannot be kept from {Act(of)}", of);
            }
        return null;
    }

    static string Act(ActClass of) => of switch
    {
        ActClass.Read => "reading files",
        ActClass.Write => "writing files",
        ActClass.Run => "running commands",
        ActClass.Fetch => "fetching from the web",
        ActClass.Helper => "starting helpers of its own",
        _ => "using its other tools",
    };

    /// <summary>The whole sentence, for the record and for agents.</summary>
    internal static string Said(Unfit unfit) => $"{Name(unfit.Cast)} {unfit.Why}";

    /// <summary>Why an attempt cannot run on its cast: what configuration refused, or the driver's own bar. None where it can.</summary>
    internal static string? Unavailable(Given given, Card? card, bool readOnly) =>
        given.Refusal ?? (Of(given.Cast, card, given.Own, readOnly) is { } unfit ? Said(unfit) : null);
}
