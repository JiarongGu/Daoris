using Daoris.Copies;
using Daoris.Kernel;

namespace Daoris.Delivery;

/// <summary>Land: one at a time per line, under its key. A line that moved since the checks ran is proved again as merged; a conflict goes
/// back to the builder to rebase, and waits on root only once those tries are spent.</summary>
public sealed partial class Delivery
{
    /// <summary>How many times a landing's landing conflict is sent back to its builder before root is the party.</summary>
    const int RebaseTries = 2;

    /// <summary>How many times the line may move under one landing, each time proved again, before it is a block its recheck looks at again.</summary>
    const int MovedTries = 5;

    /// <summary>The key a check's pass on a merge result is kept under, apart from its pass on the candidate: a pass on one never stands for the other.</summary>
    const string MergedCheck = "merge:";

    /// <summary>A landing conflict: the candidate, the line and where it stands, and the paths.</summary>
    sealed record Conflict(string Candidate, string Line, string Tip, IReadOnlyList<string> Paths);

    /// <summary>What proving a merge result came to: the result proved, or the conflict that made no result; both null where nothing may land now.</summary>
    sealed record Merged(MergeResult? Proved, Conflict? Conflict = null);

    async Task LandCandidateAsync(string id, LandingState landing, CancellationToken ct)
    {
        var declaration = Declaration.At(options.Locate(new RepoId(landing.Land.Repo)));
        if (declaration.Route is { } route)
        {
            await RouteAsync(id, landing, declaration, route, ct);
            return;
        }
        if (landing.Deciding is { } open)   // the decision is asked: its answer wakes the landing
        {
            await DecidedAsync(id, open);
            return;
        }
        var conflict = await LandOnLineAsync(id, landing, ct);
        if (conflict is not null) await DecideAsync(id, conflict, ct);   // after the key is let go: the answer may take a day
    }

    /// <summary>Lands under the line's key; returns the conflict where the tries are spent and someone must decide.</summary>
    async Task<Conflict?> LandOnLineAsync(string id, LandingState landing, CancellationToken ct)
    {
        var repo = new RepoId(landing.Land.Repo);
        var line = landing.Land.Line;
        var kind = LandKind(repo.Value, line);
        var asked = landing.Candidate!.Commit;
        if (landing.Block is null && options.Scheduler.Of(kind).Count > 0) Block(id, new Blocked(Step.Land, "land", "", []));   // when the wait begins
        // The scheduler tells the rows once the landing is in the queue; a landing back after a restart asks with the time its wait began, so it keeps its place.
        await using var lease = await options.Scheduler.TakeAsync(AdmissionRequest.Key(kind, id) with { Since = landing.Block?.On == "land" ? landing.BlockedAt : null }, ct);

        // What a restart, a stop or a new submit did while this look waited: only the candidate that was judged ready goes on.
        landing = Fold(id);
        if (landing.Candidate?.Commit != asked || Judgement.Of(landing, Requirements(landing)).Step != Step.Land) return null;
        var declaration = Declaration.At(options.Locate(repo));
        var generated = declaration.Generated;
        Proof proof;
        string? before = null;   // the line's tip the merge was proved on: what the landing's work is read from
        for (var tries = 1; ; tries++)
        {
            landing = Fold(id);
            proof = await options.Copies.IsOnAsync(repo, asked, line, ct, generated);
            if (proof.Answer == Landing.Unknown)
            {
                if (proof.ConflictPaths.Count > 0) return Conflicted(id, asked, line, proof.LineTip, proof.ConflictPaths);
                Block(id, new Blocked(Step.Land, "git", proof.How, []));
                return null;
            }
            if (proof.Answer == Landing.Landed) break;
            var merged = await ProvedAsMergedAsync(id, landing, declaration, ct);
            if (merged.Proved is not { } proved) return merged.Conflict;
            if (!Standing(id, asked)) return null;   // the last look before the line is written: a stop or a new submit since the checks ended
            try { await options.Copies.MergeToLineAsync(repo, asked, line, CancellationToken.None, generated, before = proved.LineTip); }   // only the tree the checks saw: a moved line is proved again
            catch (CopyRefusedException e) when (e.Reason.Key == CopyRefusedException.Moved && tries < MovedTries)
            {
                before = null;
                continue;
            }
            proof = await options.Copies.IsOnAsync(repo, asked, line, ct, generated);
            if (proof.Answer != Landing.Landed)
            {
                Block(id, new Blocked(Step.Land, "git", $"the line does not hold the candidate after the merge ({proof.How})", []));
                return null;
            }
            break;
        }
        if (declaration.Push)   // only after the proof; a landing cut off before its push pushes now
        {
            try { await options.Copies.PushAsync(repo, line, ct); }
            catch (CopyRefusedException e)
            {
                Block(id, new Blocked(Step.Land, "push", e.Message, []));
                return null;
            }
        }
        Append(id, new Landed(proof.LineTip, before));
        return null;
    }

    /// <summary>How long a route's plugin has to answer that it performed the landing.</summary>
    static readonly TimeSpan RouteDeadline = TimeSpan.FromMinutes(5);

    /// <summary>Lands through the route the declaration names (a plugin's, D387), under the key `&lt;landing&gt;/&lt;commit&gt;`, telling it the address of the
    /// push remote (D388): the branch pushed where the declaration says push, the perform written as intended before it is sent (an outside effect,
    /// D387.2), and `Landed` written only where Copies finds the candidate on the line, which each act first brings up to origin's (a merge on the host).
    /// Until then the landing waits on `route`, woken by each request's end and its recheck. A pass (the perform's, or the state's that what was done stands
    /// open or merged) is told, and each recheck asks the key's state again: a merge it names is a hint, never the proof. A state refused (what was done
    /// was abandoned) ends the wait in the supervisor's decision, while the recheck still reads the line. A perform that did nothing (red) is told, then
    /// performed again at the recheck; any other that did not pass (refused, broken, timed out, no answer recorded) is reconciled by asking the key's
    /// state at once; every other answer is told first and acted on at the recheck: an uncertain state is asked again, never taken as abandoned, and a
    /// state that says nothing was done performs again then, never at once, so a route that keeps refusing is asked once a recheck.</summary>
    async Task RouteAsync(string id, LandingState landing, Declaration declaration, string route, CancellationToken ct)
    {
        var (repo, commit) = (new RepoId(landing.Land.Repo), landing.Candidate!.Commit);
        var key = $"{id}/{commit}";
        await options.Copies.FetchLineAsync(repo, landing.Land.Line, ct);   // a line that diverged from origin's is a block that says so
        var proof = await options.Copies.IsOnAsync(repo, commit, landing.Land.Line, ct, declaration.Generated);
        if (proof.Answer == Landing.Landed)
        {
            Append(id, new Landed(proof.LineTip, landing.Routing?.Tip));   // read from where the route was last asked; a decision still asked is withdrawn
            return;
        }
        if (landing.Deciding is { } deciding)   // abandoned: the decision's answer wakes the landing, and its recheck reads the line again (a merge by hand)
        {
            Block(id, new Blocked(Step.Land, "abandoned", deciding.Abandoned ?? "", []));
            await DecidedAsync(id, deciding);
            return;
        }
        if (options.Routes is not { } routes)
        {
            Block(id, new Blocked(Step.Land, "route", $"nothing here serves the route '{route}'", []));
            return;
        }
        var kind = RouteCall.Perform;
        if (landing.Routing is { } at)
        {
            var asked = at.Request is { } open ? options.Bus.Request(open) : null;
            if (asked is { End: null })
            {
                WakeAtEnd(id, asked.Id);
                return;
            }
            var said = asked?.End;
            if (at.Ask == RouteCall.State && said?.Outcome == Outcome.Refused)   // abandoned: no line will come, so the wait ends in a decision
            {
                var gone = $"{route} says what it did under {key} was abandoned: {said.Words}";
                Block(id, new Blocked(Step.Land, "abandoned", gone, []));
                await DecideAsync(id, new Deciding("supervisor", "", commit, landing.Land.Line, "", [], gone), gone,
                    "the builder is sent back to revise the change and submit it again, which the route performs anew", "the landing stops with this as its reason, and its copy is saved and freed", ct);
                return;
            }
            kind = said?.Outcome == Outcome.Red ? RouteCall.Perform : RouteCall.State;   // red: a perform it refused, or a state that says nothing was done
            var reconcile = at.Ask == RouteCall.Perform && said?.Outcome is not (Outcome.Pass or Outcome.Red);   // an uncertain perform: its state at once
            var why = said is null ? $"{route}: what it did under {key} is not known"
                : said.Outcome == Outcome.Pass ? $"{route}: {said.Words}; the line does not hold the candidate yet" : $"{route} answered {said.Outcome}: {said.Words}";
            if (!reconcile && landing.Block?.Why != why)   // told; its recheck asks again
            {
                Block(id, new Blocked(Step.Land, "route", why, []));
                return;
            }
        }
        var remote = await options.Copies.RemoteAsync(repo, ct);   // one that cannot be read is a block that says why, never a guess
        if (kind == RouteCall.Perform)
        {
            if (declaration.Push) await options.Copies.PushAsync(repo, id, ct);
            Append(id, new Routed(route, commit, kind, Tip: proof.LineTip));
        }
        var request = routes.Ask(kind, new RouteCall(route, repo.Value, id, landing.Land.Line, commit, key, remote), id, options.Self, clock.GetUtcNow() + RouteDeadline);
        Append(id, new Routed(route, commit, kind, request, proof.LineTip));
        Block(id, new Blocked(Step.Land, "route", kind == RouteCall.Perform ? $"asked {route} to land it" : $"asked {route} what became of what it did under {key}", []));
        WakeAtEnd(id, request);
    }

    /// <summary>A request ending (a route's, a review's) wakes the landing, waited on once per request.</summary>
    void WakeAtEnd(string id, string request)
    {
        lock (sync) if (!waiting.Add(request)) return;
        _ = options.Bus.WaitAsync(new Wait(Request: request), life.Token).ContinueWith(t =>
        {
            lock (sync) waiting.Remove(request);
            if (t.IsCompletedSuccessfully) Wake(id);
        }, TaskScheduler.Default);
    }

    /// <summary>Whether the landing still stands at the candidate that was judged ready: not stopped, no other candidate submitted.</summary>
    bool Standing(string id, string asked) => Fold(id) is { Stopped: null, Red: null } now && now.Candidate?.Commit == asked;   // a red (root's stop among them) sent it back

    /// <summary>Whether the candidate may land: the checks passed on its own tree, and where the line moved so that the merge makes another tree,
    /// they pass on that tree too, in a copy of its own. A red there ends the act for the candidate; a check that gives no answer is a block its recheck looks at again.
    /// Returns the merge result proved, whose line tip is the one it must land on, or the conflict;
    /// neither where nothing may land now.</summary>
    async Task<Merged> ProvedAsMergedAsync(string id, LandingState landing, Declaration declaration, CancellationToken ct)
    {
        var repo = new RepoId(landing.Land.Repo);
        var asked = landing.Candidate!;
        var merged = await options.Copies.MergeResultAsync(repo, asked.Commit, landing.Land.Line, ct, declaration.Generated);
        if (merged.Commit.Length == 0) return new Merged(null, Conflicted(id, asked.Commit, landing.Land.Line, merged.LineTip, merged.ConflictPaths));
        if (merged.Tree == asked.Tree) return new Merged(merged);   // the line's moves are in the candidate already, or the candidate is on its tip

        await using var copy = new ProveCopy(options.Copies, repo, "prove/" + id, id + ":merge");
        foreach (var check in declaration.Checks.Where(c => c.Run is not null))
        {
            if (landing.Kept.TryGetValue(MergedCheck + check.Name, out var kept) && kept.Key == merged.Tree) continue;
            var span = TimeSpan.FromMinutes(check.Minutes ?? DefaultCheckMinutes);
            var path = await copy.PathAsync(merged.Commit, ct);   // the copy first: waiting for one holds no lease of the machine
            await using var lease = await LeaseAsync(check, id, repo, ct);
            span = lease.Stretch(span);
            if (OpenCheck(id, MergedCheck + check.Name, "check:" + check.Name, merged.Tree, span, asked.Commit) is not { } request) return new Merged(null);
            Result result;
            try { result = await RunCheckAsync(id, check, path, merged.Tree, span * options.Minute.TotalMinutes, ct, lease); }
            catch (Exception e) when (e is not OperationCanceledException) { result = new Result(Outcome.Broken, e.Message, null); }
            lock (sync)   // the check and its end are one step: a stop or a submit cannot come between them
            {
                var now = Fold(id);
                if (now.Stopped is not null || now.Red is not null || now.Candidate?.Commit != asked.Commit) return new Merged(null);   // its request is withdrawn
                options.Bus.End(request, result.Outcome, result.Findings ?? "", options.Self, result.Tier);
                if (result.Outcome == Outcome.Red)
                    Append(id, new Red(check.Name, $"{check.Name} fails on the merge with '{landing.Land.Line}' (at {merged.LineTip[..8]}), though it passed on the change alone:\n{result.Findings}", asked.Commit, Moved: result.Moved));
                else if (result.Outcome != Outcome.Pass) Block(id, new Blocked(Step.Land, "fault", $"{check.Name} gave no answer on the merge with '{landing.Land.Line}': {result.Outcome}", []));
            }
            if (result.Outcome != Outcome.Pass) return new Merged(null);
            landing = Fold(id);
        }
        return new Merged(merged);
    }

    /// <summary>A landing conflict: sent back to the builder as a red naming the paths and where the line stands, to rebase onto and submit
    /// again, until the tries in a row are spent; then it is returned, the landing waits as `conflict` and someone decides.</summary>
    Conflict? Conflicted(string id, string asked, string line, string tip, IReadOnlyList<string> paths)
    {
        if (Fold(id).Conflicts >= RebaseTries)
        {
            Block(id, new Blocked(Step.Land, "conflict", $"the change still conflicts with '{line}'", paths));
            return new Conflict(asked, line, tip, paths);
        }
        Append(id, new Red("conflict", $"The change conflicts with '{line}' in {Files(paths)}. The line is at {Short(tip)} now: rebase your work onto it, resolve these files and submit again.", asked));
        return null;
    }

    static string Files(IReadOnlyList<string> paths) => string.Join(", ", paths.Select(p => $"`{p}`"));

    static string Short(string sha) => sha[..Math.Min(8, sha.Length)];

    /// <summary>The way out once the rebases are spent: the session's supervisor decides.</summary>
    Task DecideAsync(string id, Conflict conflict, CancellationToken ct) => DecideAsync(id, new Deciding("supervisor", "", conflict.Candidate, conflict.Line, conflict.Tip, conflict.Paths),
        $"the change to '{conflict.Line}' still conflicts with it in {Files(conflict.Paths)} after {RebaseTries} rebases in a row (the line is at {Short(conflict.Tip)})",
        "the builder is sent back to rebase onto the line once more and submit again", "the landing stops with this conflict as its reason, and its copy is saved and freed", ct);

    /// <summary>What code cannot settle (a conflict the rebases did not, a route's landing abandoned) is put to the session's supervisor, through the work
    /// unit's question with its deadline; where nobody supervises, the question waits vacant and its exit reaches root. The landing waits on the
    /// question as a fact (`Deciding`).</summary>
    async Task DecideAsync(string id, Deciding asking, string why, string ifYes, string ifNo, CancellationToken ct)
    {
        var request = await options.Reviews.AskAsync(new SessionId(id), new RepoId(Fold(id).Land.Repo), asking.Commit, asking.Role, why, ct, ifYes, ifNo, IReviews.Land);
        if (!Standing(id, asking.Commit))   // the landing moved on while it was asked: the question is about what no longer is
        {
            options.Bus.End(request, Outcome.Refused, Withdrawn, options.Self, evidence: Withdrawn);
            return;
        }
        var deciding = asking with { Question = request };
        Append(id, deciding);
        await DecidedAsync(id, deciding);
    }

    /// <summary>The decision's answer, once its request has ended (its end wakes the landing, and a restart reads it again; no receipt is written): yes sends
    /// the builder back, for one more rebase or to revise what the route abandoned; anything else stops the landing with the answer.</summary>
    async Task DecidedAsync(string id, Deciding asked)
    {
        if (options.Bus.Request(asked.Question)?.End is not { } answer) { WakeAtEnd(id, asked.Question); return; }
        if (Standing(id, asked.Commit))
        {
            var said = string.IsNullOrWhiteSpace(answer.Words) ? "" : $": {answer.Words}";
            var yes = answer.Outcome == Outcome.Pass;
            if (asked.Abandoned is { } gone)
                Append(id, yes ? new Red("route", $"{gone}, and the {asked.Role} allowed another try{said}. Revise the change and submit it again.", asked.Commit, asked.Question)
                    : new Stopped($"{gone}, and the {asked.Role} said no{said}", asked.Question, DeliveryWords.Say(DeliveryWords.StopAbandoned, ("why", gone))));
            else if (yes)
                Append(id, new Red("conflict", $"The change conflicts with '{asked.Line}' in {Files(asked.Paths)}, and the {asked.Role} allowed one more rebase{said}. The line is at {Short(asked.Tip)} now: rebase your work onto it, resolve these files and submit again.", asked.Commit, asked.Question));
            else Append(id, new Stopped($"the change conflicts with '{asked.Line}' in {string.Join(", ", asked.Paths)}, and the {asked.Role} said no{said}", asked.Question,
                DeliveryWords.Say(DeliveryWords.StopConflict, ("line", asked.Line), ("paths", Daoris.Kernel.Rows.Words.List(asked.Paths)))));
        }
    }
}
