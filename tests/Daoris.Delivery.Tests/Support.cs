using Daoris.Kernel;

namespace Daoris.Delivery.Tests;

/// <summary>Requests as a pure fold of a session's facts reads them, without a bus: what a table of facts needs.</summary>
sealed class Requests
{
    readonly Dictionary<string, RequestState> all = [];

    public RequestState? Of(string id) => all.GetValueOrDefault(id);

    /// <summary>A request opened: a check bound to the key it judged, or a review (its subject a question's).</summary>
    public Requested Ask(string requirement, string commit, string kind = "check", string? key = null, string? answerer = null, DateTimeOffset? deadline = null)
    {
        var id = "rq-" + all.Count;
        var subject = kind == "check" ? $"r/{requirement}@{key}" : "n-" + id;
        all[id] = new RequestState(id, new Request(answerer ?? (kind == "check" ? "check:" + requirement : requirement), deadline ?? DateTimeOffset.MaxValue, subject, kind), null);
        return new Requested(requirement, id, commit);
    }

    public Requested End(Requested asked, Outcome outcome, DateTimeOffset at, string words = "", string by = "delivery", string? tier = null, string? evidence = null)
    {
        all[asked.Request] = all[asked.Request] with { End = new Reply(outcome, words, by, tier, at, evidence) };
        return asked;
    }
}

