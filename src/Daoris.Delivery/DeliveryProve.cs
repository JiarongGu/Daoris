using Daoris.Copies;
using Daoris.Kernel;

namespace Daoris.Delivery;

/// <summary>Prove: each open requirement, in order, is one bus request, and the run waits on its end. A declared check or a reading is a request Delivery opens and ends (kind `check`, its subject
/// `&lt;repo&gt;/&lt;name&gt;@&lt;tree or change&gt;`); a review the policy makes the landing's is one Work opens and ends. Pass goes on to the next requirement; Red ends the act for the candidate with the findings, the session told;
/// Broken is asked again after 1, 4 and 16 minutes; a check not given (refused, timed out, broken for good, a reader nobody is seated for or the makers unknown) is root's at once: yes passes it, no (the card's red or the console's refusal) is a red, and no answer in time stops the run.</summary>
public sealed partial class Delivery
{
    const int DefaultCheckMinutes = 15, DefaultReaderMinutes = 20;

    internal const string CheckKind = "check";
    /// <summary>The evidence of an end by the run itself of a request it no longer wants answered (superseded candidate, ended run): no answer.</summary>
    public const string Withdrawn = "withdrawn";
    /// <summary>How long past its check's limit the bus waits before it ends a check nobody ended: only an orphan is.</summary>
    static readonly TimeSpan CheckGrace = TimeSpan.FromMinutes(1);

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
        await using var copy = new ProveCopy(options.Copies, new RepoId(Fold(id).Land.Repo), "prove/" + id, id + ":prove");
        while (true)
        {
            var run = Fold(id);
            if (run.Stopped is not null || run.Landed is not null || run.Candidate is null) return;
            var needs = Requirements(run);
            if (run.Said is { } said)   // a review answered no, or a check found red, and the run has not yet acted on it
            {
                lock (sync)
                    if (Standing(id, run.Candidate.Commit))
                        Append(id, said.Outcome == Outcome.Red ? new Red(said.Requirement, said.Findings ?? "", run.Candidate.Commit, Review: Named(needs, said.Requirement).Review)
                            : new Stopped($"{said.Requirement} did not pass: {said.Outcome}", Said: DeliveryWords.Parted(DeliveryWords.StopHolder, ("requirement", DeliveryWords.Requirement(Named(needs, said.Requirement))), ("outcome", said.Outcome.Worded()))));
                continue;
            }
            if (run.Open is { } open)
            {
                if (!open.Check) { WakeAtEnd(id, open.Request); return; }   // a review: its end wakes the run
                options.Bus.End(open.Request, Outcome.Broken, "the host restarted while this was asked", options.Self);   // this look holds the run, so a check still open belongs to a host that is gone
                continue;
            }
            if (Judgement.Of(run, needs) is not { Step: Step.Prove } waiting) return;
            if (waiting.On == "requirement:" + IReviews.Denied) { Denies(id, run); Append(id, new Stopped("a rule denies landing these paths")); return; }   // no holder of "deny" is asked
            if (!await AskNextAsync(id, run, Named(needs, waiting.On["requirement:".Length..]), copy, ct)) return;
        }
    }

    static Need Named(IReadOnlyList<Need> needs, string name) => needs.FirstOrDefault(n => n.Name == name) ?? new Need(name);   // one the policy no longer asks is kept as a check

    /// <summary>Asks the next party; false where nothing can be asked now (a broken answer is being waited out, or the run moved on).</summary>
    async Task<bool> AskNextAsync(string id, RunState run, Need need, ProveCopy copy, CancellationToken ct)
    {
        var requirement = need.Name;
        var declaration = Declaration.At(options.Locate(new RepoId(run.Land.Repo)));
        if (declaration.Checks.FirstOrDefault(c => c.Name == requirement) is not { } check)
            return await AskReviewAsync(id, run, requirement, requirement, "no reviewer is ready", ct: ct);   // a review the policy makes this landing's: the role's holder, or the owner
        var mine = run.History.Where(h => h.Requirement == requirement && h.Check).ToList();
        if (Judgement.RetryAt(mine) is { } at)
        {
            if (clock.Now < at)
            {
                Due(id, at);
                return false;
            }
        }
        else if (mine.LastOrDefault() is { } last) return await NotGivenAsync(id, run, requirement, $"{last.Outcome}{(last.Findings is null ? "" : ": " + last.Findings)}", ct);   // refused, timed out, or broken three times
        else if (Unreadable(id, run, check) is { } why) return await NotGivenAsync(id, run, requirement, why, ct);
        return await AskCheckAsync(id, run, need, check, copy, ct);
    }

    /// <summary>Puts a review to Work: the id of the bus request it opened, which the run waits on once its own fact names it.</summary>
    async Task<bool> AskReviewAsync(string id, RunState run, string requirement, string role, string why, string ifYes = "", string ifNo = "", CancellationToken ct = default)
    {
        var commit = run.Candidate!.Commit;
        var request = await options.Reviews.AskAsync(new SessionId(id), new RepoId(run.Land.Repo), commit, role, why, ct, ifYes, ifNo, paths: run.Paths, makers: Makers(id), requirement: requirement);   // the vacancy carries one nobody holds
        lock (sync)
        {
            if (Standing(id, commit)) Append(id, new Requested(requirement, request, commit));   // the open request waits on its answer
            else options.Bus.End(request, Outcome.Refused, Withdrawn, options.Self, evidence: Withdrawn);
        }
        return true;
    }

    /// <summary>A check not given goes to root at once, with what was tried: yes passes the check, no sends the change back.</summary>
    Task<bool> NotGivenAsync(string id, RunState run, string requirement, string why, CancellationToken ct) =>
        AskReviewAsync(id, run, requirement, IReviews.Root, $"{requirement} could not be given: {why}", "the check passes and the run goes on", "the change goes back to its builder as a red", ct);

    /// <summary>Why a reading cannot start: nobody is seated for its role, or the makers are not all known. Null for a command.</summary>
    string? Unreadable(string id, RunState run, Check check)
    {
        if (check.Role is not { } role) return null;
        if (options.Inquirer is null || options.Seats.Of(role, new RepoId(run.Land.Repo)) is null) return $"nobody is seated as {role}";
        return Makers(id) is { Count: > 0 } makers && makers.All(m => options.Actors.Get(m) is not null) ? null : "the sessions that made the work are not known";
    }

    async Task<bool> AskCheckAsync(string id, RunState run, Need need, Check check, ProveCopy copy, CancellationToken ct)
    {
        var requirement = need.Name;
        var span = TimeSpan.FromMinutes(check.Minutes ?? (check.Role is null ? DefaultCheckMinutes : DefaultReaderMinutes));
        // A heavy check's time begins when its place is granted, so the request, with its deadline, is opened then.
        await using var place = check.Run is null ? null : await HeavyPlaceAsync(check, id, $"check {check.Name}", $"{id}:{check.Name}", ct);
        var path = await copy.PathAsync(run.Candidate!.Commit, ct);
        Seat? seat = null;
        if (check.Run is null && (seat = options.Seats.Of(check.Role!, new RepoId(run.Land.Repo))) is null) return await NotGivenAsync(id, run, requirement, $"nobody is seated as {check.Role}", ct);   // cast away while the copy was taken
        // A reading is its own session, as a holder is: never one that made the work.
        var by = seat is null ? options.Self : options.Actors.Mint(ActorKind.Agent, null, new ActorScope(check.Role!, Agent: seat.Agent));
        if (OpenCheck(id, requirement, check.Run is not null ? "check:" + check.Name : "role:" + check.Role, RunState.KeyOf(need, run.Candidate), span, run.Candidate.Commit) is not { } request) return false;
        Result result;
        try { result = check.Run is not null ? await RunCheckAsync(id, check, path, run.Candidate.Tree, span * options.Minute.TotalMinutes, ct) : await ReadAsync(id, run, seat!, path, span * options.Minute.TotalMinutes, ct); }
        catch (Exception e) when (e is not OperationCanceledException) { result = new Result(Outcome.Broken, e.Message, null); }
        return EndCheck(id, request, need, run.Candidate, result, by);
    }

    /// <summary>Opens the request of a check about what it judges (`&lt;repo&gt;/&lt;name&gt;@&lt;key&gt;`) as the unit's own job and names it in the run's log; null where the run moved on meanwhile.</summary>
    string? OpenCheck(string id, string requirement, string answerer, string key, TimeSpan span, string commit)
    {
        lock (sync)   // the look and the open are one step: a submit cannot come between them
        {
            if (Fold(id) is not { Stopped: null, Red: null } now || now.Candidate?.Commit != commit) return null;
            var request = options.Bus.Open(new Request(answerer, clock.Now + span + CheckGrace, $"{now.Land.Repo}/{requirement}@{key}", CheckKind), options.Self);
            Append(id, new Requested(requirement, request, commit));
            return request;
        }
    }

    /// <summary>Ends the check's request with its outcome, findings, tier and who answered, unless the run moved on meanwhile. Separation is applied here, where the run's candidate's check ends (the merged tree's check, an
    /// orphan and a withdrawal end theirs by the unit's own job, which is never a maker's): an answer from a session that made the work is refused, never a pass. The reader's minted session is
    /// not handed to the inquirer (`InquiryAsk` carries no actor, and a new field is a new port), so this guards the identity the unit minted, not the process that read. A red is written for the builder.</summary>
    bool EndCheck(string id, string request, Need need, Candidate asked, Result result, Actor by)
    {
        lock (sync)   // the look and the end are one step: a submit cannot come between them
        {
            if (!Standing(id, asked.Commit)) return false;
            var makers = Makers(id).Select(options.Actors.Get).OfType<Actor>().ToList();
            if (!Separation.Allows(by, makers)) result = new Result(Outcome.Refused, "the answer came from a session that made the work", result.Tier);
            options.Bus.End(request, result.Outcome, result.Findings ?? "", by, result.Tier);
            if (result.Outcome == Outcome.Red) Append(id, new Red(need.Name, result.Findings ?? "", asked.Commit, Moved: result.Moved));
            return true;
        }
    }
}

/// <summary>What a review or check answered: the outcome, its findings (a red's, or the words of a refusal) and the tier that ran where a model did.</summary>
sealed record Result(Outcome Outcome, string? Findings, string? Tier, bool Moved = false);
