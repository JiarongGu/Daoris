using Daoris.Copies;
using Daoris.Kernel;

namespace Daoris.Delivery;

/// <summary>Prove: each open requirement, in order, is one bus request, and the landing waits on its end. A declared check or a reading is a request Delivery opens and ends (kind `check`, its subject
/// `&lt;repo&gt;/&lt;name&gt;@&lt;tree or change&gt;`); a review the policy makes the landing's is one Work opens and ends. Pass goes on to the next requirement; Red ends the act for the candidate with the findings, the session told;
/// Broken is asked again after 1, 4 and 16 minutes; a check not given (refused, timed out, broken for good, a reader nobody is seated for) is root's at once: yes passes it, no (the card's red or the console's refusal) is a red, and no answer in time stops the landing.</summary>
public sealed partial class Delivery
{
    const int DefaultCheckMinutes = 15, DefaultReaderMinutes = 20;

    internal const string CheckKind = "check";
    /// <summary>The evidence of an end by the landing itself of a request it no longer wants answered (superseded candidate, ended landing): no answer.</summary>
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
            var landing = Fold(id);
            if (landing.Stopped is not null || landing.Landed is not null || landing.Candidate is null) return;
            var needs = Requirements(landing);
            if (landing.Said is { } said)   // a review answered no, or a check found red, and the landing has not yet acted on it
            {
                lock (sync)
                    if (Standing(id, landing.Candidate.Commit))
                        Append(id, said.Outcome == Outcome.Red ? new Red(said.Requirement, said.Findings ?? "", landing.Candidate.Commit, Review: Named(needs, said.Requirement).Review)
                            : new Stopped($"{said.Requirement} did not pass: {said.Outcome}", Said: DeliveryWords.Parted(DeliveryWords.StopHolder, ("requirement", DeliveryWords.Requirement(Named(needs, said.Requirement))), ("outcome", said.Outcome.Worded()))));
                continue;
            }
            if (landing.Open is { } open)
            {
                if (!open.Check) { WakeAtEnd(id, open.Request); return; }   // a review: its end wakes the landing
                options.Bus.End(open.Request, Outcome.Broken, "the host restarted while this was asked", options.Self);   // this look holds the landing, so a check still open belongs to a host that is gone
                continue;
            }
            if (Judgement.Of(landing, needs) is not { Step: Step.Prove } waiting) return;
            if (waiting.On == "requirement:" + IReviews.Denied) { Denies(id, landing); Append(id, new Stopped("a rule denies landing these paths")); return; }   // no holder of "deny" is asked
            if (!await AskNextAsync(id, landing, Named(needs, waiting.On["requirement:".Length..]), copy, ct)) return;
        }
    }

    static Need Named(IReadOnlyList<Need> needs, string name) => needs.FirstOrDefault(n => n.Name == name) ?? new Need(name);   // one the policy no longer asks is kept as a check

    /// <summary>Asks the next party; false where nothing can be asked now (a broken answer is being waited out, or the landing moved on).</summary>
    async Task<bool> AskNextAsync(string id, LandingState landing, Need need, ProveCopy copy, CancellationToken ct)
    {
        var requirement = need.Name;
        var declaration = Declaration.At(options.Locate(new RepoId(landing.Land.Repo)));
        if (declaration.Checks.FirstOrDefault(c => c.Name == requirement) is not { } check)
            return await AskReviewAsync(id, landing, requirement, requirement, "no reviewer is ready", ct: ct);   // a review the policy makes this landing's: the role's holder, or root
        var mine = landing.History.Where(h => h.Requirement == requirement && h.Check).ToList();
        if (Judgement.RetryAt(mine) is { } at)
        {
            if (clock.Now < at)
            {
                Due(id, at);
                return false;
            }
        }
        else if (mine.LastOrDefault() is { } last) return await NotGivenAsync(id, landing, requirement, $"{last.Outcome}{(last.Findings is null ? "" : ": " + last.Findings)}", ct);   // refused, timed out, or broken three times
        else if (Unreadable(id, landing, check) is { } why) return await NotGivenAsync(id, landing, requirement, why, ct);
        return await AskCheckAsync(id, landing, need, check, copy, ct);
    }

    /// <summary>Puts a review to Work: the id of the bus request it opened, which the landing waits on once its own fact names it.</summary>
    async Task<bool> AskReviewAsync(string id, LandingState landing, string requirement, string role, string why, string ifYes = "", string ifNo = "", CancellationToken ct = default)
    {
        var commit = landing.Candidate!.Commit;
        var request = await options.Reviews.AskAsync(new SessionId(id), new RepoId(landing.Land.Repo), commit, role, why, ct, ifYes, ifNo, paths: landing.Paths, requirement: requirement);   // the vacancy carries one nobody holds
        lock (sync)
        {
            if (Standing(id, commit)) Append(id, new Requested(requirement, request, commit));   // the open request waits on its answer
            else options.Bus.End(request, Outcome.Refused, Withdrawn, options.Self, evidence: Withdrawn);
        }
        return true;
    }

    /// <summary>A check not given goes to root at once, with what was tried: yes passes the check, no sends the change back.</summary>
    Task<bool> NotGivenAsync(string id, LandingState landing, string requirement, string why, CancellationToken ct) =>
        AskReviewAsync(id, landing, requirement, IReviews.Root, $"{requirement} could not be given: {why}", "the check passes and the landing goes on", "the change goes back to its builder as a red", ct);

    /// <summary>Why a reading cannot start: nobody is seated for its role. Null for a command.</summary>
    string? Unreadable(string id, LandingState landing, Check check)
    {
        if (check.Role is not { } role) return null;
        return options.Inquirer is null || options.Seats.Of(role, new RepoId(landing.Land.Repo)) is null ? $"nobody is seated as {role}" : null;
    }

    async Task<bool> AskCheckAsync(string id, LandingState landing, Need need, Check check, ProveCopy copy, CancellationToken ct)
    {
        var requirement = need.Name;
        var span = TimeSpan.FromMinutes(check.Minutes ?? (check.Role is null ? DefaultCheckMinutes : DefaultReaderMinutes));
        // A check's time begins when its place is granted, so the request, with its deadline, is opened then, over the stretched span where the machine was busy.
        var path = await copy.PathAsync(landing.Candidate!.Commit, ct);   // the copy first: waiting for one holds no place of the machine
        await using var place = check.Run is null ? null : await PlaceAsync(check, id, new RepoId(landing.Land.Repo), ct);
        span = place?.Stretch(span) ?? span;
        Seat? seat = null;
        if (check.Run is null && (seat = options.Seats.Of(check.Role!, new RepoId(landing.Land.Repo))) is null) return await NotGivenAsync(id, landing, requirement, $"nobody is seated as {check.Role}", ct);   // cast away while the copy was taken
        // A reading is its own session, as a holder is: never one that made the work.
        var by = seat is null ? options.Self : options.Actors.Mint(ActorKind.Agent, null, new ActorScope(check.Role!, Agent: seat.Agent));
        // A reading waits for the machine after its request opens (its session is admitted at its start), as long as its span: its deadline leaves it that wait and its whole span.
        if (OpenCheck(id, requirement, check.Run is not null ? "check:" + check.Name : "role:" + check.Role, LandingState.KeyOf(need, landing.Candidate), (check.Run is null ? span : TimeSpan.Zero) + span, landing.Candidate.Commit) is not { } request) return false;
        Result result;
        try { result = check.Run is not null ? await RunCheckAsync(id, check, path, landing.Candidate.Tree, span * options.Minute.TotalMinutes, ct, place) : await ReadAsync(id, landing, seat!, path, span * options.Minute.TotalMinutes, ct); }
        catch (Exception e) when (e is not OperationCanceledException) { result = new Result(Outcome.Broken, e.Message, null); }
        return EndCheck(id, request, need, landing.Candidate, result, by);
    }

    /// <summary>Opens the request of a check about what it judges (`&lt;repo&gt;/&lt;name&gt;@&lt;key&gt;`) as the unit's own job and names it in the landing's log; null where the landing moved on meanwhile.</summary>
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

    /// <summary>Ends the check's request with its outcome, findings, tier and who answered, unless the landing moved on meanwhile. Separation is applied here, where the landing's candidate's check ends (the merged tree's check, an
    /// orphan and a withdrawal end theirs by the unit's own job, which is never a maker's): an answer from a session that made the work is refused, never a pass. The reader's minted session is
    /// not handed to the inquirer (`InquiryAsk` carries no actor, and a new field is a new port), so this guards the identity the unit minted, not the process that read. A red is written for the builder.</summary>
    bool EndCheck(string id, string request, Need need, Candidate asked, Result result, Actor by)
    {
        lock (sync)   // the look and the end are one step: a submit cannot come between them
        {
            if (!Standing(id, asked.Commit)) return false;
            if (!Separation.Allows(by, id)) result = new Result(Outcome.Refused, "the answer came from a session that made the work", result.Tier);
            options.Bus.End(request, result.Outcome, result.Findings ?? "", by, result.Tier);
            if (result.Outcome == Outcome.Red) Append(id, new Red(need.Name, result.Findings ?? "", asked.Commit, Moved: result.Moved));
            return true;
        }
    }
}

/// <summary>What a review or check answered: the outcome, its findings (a red's, or the words of a refusal) and the tier that ran where a model did.</summary>
sealed record Result(Outcome Outcome, string? Findings, string? Tier, bool Moved = false);
