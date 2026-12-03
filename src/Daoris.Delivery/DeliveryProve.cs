using Daoris.Agents;
using Daoris.Copies;
using Daoris.Kernel;

namespace Daoris.Delivery;

/// <summary>Prove: each open requirement, in order, is put to the answerer it falls to, and its answer is a fact. Pass goes on to the next
/// requirement; Red sends the run back to Build with the findings; Refused and TimedOut go to one other answerer, then to the role's holder,
/// then the run stops; Broken is asked again after 1, 4 and 16 minutes and then counts as Refused.</summary>
public sealed partial class Delivery
{
    const int DefaultGateMinutes = 15, DefaultReaderMinutes = 20;

    /// <summary>Who may answer a requirement: the machine's answerers, in the order they are tried. The role's holder is never in it.</summary>
    sealed record Answerer(string Id, AgentId? Agent);

    /// <summary>The copy Prove works in: its own, a clean checkout at the candidate on a branch of its own, never the builder's working copy.
    /// Taken when the first ask needs it, and again if a new candidate arrives; returned when Prove is done.</summary>
    sealed class ProveCopy(ICopies copies, RepoId repo, string branch, string holder) : IAsyncDisposable
    {
        CopyLease? lease;
        string? commit;

        public async Task<string> PathAsync(string at, CancellationToken ct)
        {
            if (lease is not null && commit == at) return lease.Path;
            await DisposeAsync();
            lease = await copies.TakeAsync(new CopyRequest(repo, branch, at, holder), ct);
            commit = at;
            return lease.Path;
        }

        public async ValueTask DisposeAsync()
        {
            if (lease is null) return;
            var held = lease;
            lease = null;
            await copies.ReturnAsync(held, CancellationToken.None);
        }
    }

    async Task ProveAsync(string id, CancellationToken ct)
    {
        await using var copy = new ProveCopy(options.Copies, new RepoId(Fold(id).Taken.Repo), "prove/" + id, id + ":prove");
        while (true)
        {
            var run = Fold(id);
            if (run.Stopped is not null || run.Landed is not null || run.Candidate is null) return;
            var needs = Requirements(run);
            if (run.Open is { Answerer: "holder", Question: { } question } held)   // the holder's question: its answer wakes the run
            {
                if (await HeardAsync(id, question) is not { } heard) return;
                Conclude(id, run.Candidate, Named(needs, held.Requirement), new Result(heard.Outcome, heard.Findings, null), question);
                await TakeAsync(id, question);
                continue;
            }
            if (run.Open is { } orphan)   // this look holds the run, so an ask still open belongs to a host that is gone
            {
                Append(id, new Answered(orphan.Requirement, Outcome.Broken, "the host restarted while this was asked", RunState.KeyOf(Named(needs, orphan.Requirement), run.Candidate), null, run.Candidate.Commit));
                continue;
            }
            if (Judgement.Of(run, needs) is not { Step: Step.Prove } waiting) return;
            if (waiting.On == "requirement:" + IAnswerers.Denied) { Denies(id, run); Append(id, new Stopped("a rule denies landing these paths")); return; }   // no holder of "deny" is asked
            if (!await AskNextAsync(id, run, Named(needs, waiting.On["requirement:".Length..]), copy, ct)) return;
        }
    }

    static Need Named(IReadOnlyList<Need> needs, string name) => needs.FirstOrDefault(n => n.Name == name) ?? name;   // one the policy no longer asks keeps its answer as a check

    /// <summary>Asks the next party; false where nothing can be asked now (a broken answer is being waited out, or the owner has not looked).</summary>
    async Task<bool> AskNextAsync(string id, RunState run, Need need, ProveCopy copy, CancellationToken ct)
    {
        var requirement = need.Name;
        var mine = run.History.Where(h => h.Requirement == requirement).ToList();
        var last = mine.LastOrDefault();
        if (last?.Answerer == "holder")
        {
            Append(id, new Stopped($"{requirement}: {last.Outcome} from the role's holder", Said: DeliveryWords.Parted(DeliveryWords.StopHolder, ("requirement", DeliveryWords.Requirement(requirement)), ("outcome", last.Outcome.Worded()))));
            return true;
        }

        var declaration = Declaration.At(options.Locate(new RepoId(run.Taken.Repo)));
        var all = Answerers(id, requirement, declaration);
        Answerer? chosen = null;
        if (Judgement.RetryAt(mine) is { } at)
        {
            if (clock.Now < at)
            {
                Due(id, at);
                return false;
            }
            chosen = all.FirstOrDefault(a => a.Id == last!.Answerer);
        }
        if (chosen is null)
        {
            var tried = mine.Select(m => m.Answerer).Distinct().ToList();   // the first answerer, one other, then the holder
            chosen = tried.Count >= 2 ? null : all.FirstOrDefault(a => !tried.Contains(a.Id));
        }
        return chosen is null ? await AskHolderAsync(id, run, need, last, ct) : await AskAsync(id, run, need, chosen, declaration, copy, ct);
    }

    async Task<bool> AskHolderAsync(string id, RunState run, Need need, Response? last, CancellationToken ct)
    {
        var requirement = need.Name;
        var why = last is null ? "no answerer is ready" : $"{last.Outcome}{(last.Findings is null ? "" : ": " + last.Findings)}";
        var question = await options.Answerers.AskAsync(new RunId(id), new RepoId(run.Taken.Repo), run.Candidate!.Commit, requirement, why, ct, paths: run.Paths);   // the vacancy carries one nobody holds
        Append(id, new Asked(requirement, "holder", null, run.Candidate!.Commit, question));
        if (question is not null) return true;   // the open ask waits on its answer
        Append(id, new Answered(requirement, Outcome.Refused, "no work unit answers for the role", RunState.KeyOf(need, run.Candidate!), null, run.Candidate!.Commit));
        Append(id, new Stopped($"{requirement}: {why}; no work unit answers for the role", Said: DeliveryWords.Parted(DeliveryWords.StopUnanswered, ("requirement", DeliveryWords.Requirement(requirement)))));
        return true;
    }

    async Task<bool> AskAsync(string id, RunState run, Need need, Answerer who, Declaration declaration, ProveCopy copy, CancellationToken ct)
    {
        var requirement = need.Name;
        var gate = declaration.Gates.FirstOrDefault(g => g.Name == requirement);
        var span = TimeSpan.FromMinutes(gate?.Minutes ?? declaration.Readers?.Minutes ?? (gate is null ? DefaultReaderMinutes : DefaultGateMinutes));
        // A heavy gate's time begins when its place is granted, so the ask, with its deadline, is written then.
        await using var place = gate is null ? null : await HeavyPlaceAsync(gate, id, $"gate {gate.Name}", $"{id}:{gate.Name}", ct);
        var path = await copy.PathAsync(run.Candidate!.Commit, ct);
        Append(id, new Asked(requirement, who.Id, clock.Now + span, run.Candidate.Commit));
        Result result;
        try { result = gate is not null ? await RunGateAsync(id, gate, path, run.Candidate.Tree, span * options.Minute.TotalMinutes, ct) : await ReadAsync(id, run, who, path, span * options.Minute.TotalMinutes, ct); }
        catch (Exception e) when (e is not OperationCanceledException) { result = new Result(Outcome.Broken, e.Message, null); }
        return Conclude(id, run.Candidate!, need, result);
    }

    /// <summary>Writes the answer, naming the holder's question where one answered, unless the run moved on while it was asked: then it was an answer
    /// for what no longer is.</summary>
    bool Conclude(string id, Candidate asked, Need need, Result result, string? question = null)
    {
        lock (sync)   // the check and the append are one step: a submit cannot come between them
        {
            var now = Fold(id);
            if (now.Stopped is not null || now.Candidate?.Commit != asked.Commit) return false;
            Append(id, new Answered(need.Name, result.Outcome, result.Findings, RunState.KeyOf(need, asked), result.Tier, asked.Commit, question));
            if (result.Outcome == Outcome.Red) Append(id, new Red(need.Name, result.Findings ?? "", asked.Commit, Moved: result.Moved));
            return true;
        }
    }

    IReadOnlyList<Answerer> Answerers(string id, string requirement, Declaration declaration)
    {
        if (declaration.Gates.Any(g => g.Name == requirement)) return [new Answerer("gate:" + requirement, null)];
        if (requirement != "reader" || declaration.Readers is not { } readers || options.Agents is not { } agents || options.Inquirer is null) return [];
        // A reader is an agent of a family the declaration names, and nothing else: each inquiry starts a fresh session, so a reader never answers from a session that made the work.
        return [.. agents.Known.Where(info => readers.Families.Contains(info.Family, StringComparer.OrdinalIgnoreCase)).Select(info => new Answerer($"agent:{info.Id.Value}", info.Id))];
    }
}

/// <summary>What an answerer said: the outcome, its findings (a red's, or the words of a refusal) and the tier that ran where a model did.</summary>
sealed record Result(Outcome Outcome, string? Findings, string? Tier, bool Moved = false);
