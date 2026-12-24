using System.Text.Json;
using Daoris.Copies;
using Daoris.Hal.Protocol;
using Daoris.Kernel;
using static Daoris.Delivery.DeliveryProtocol;

namespace Daoris.Delivery;

public sealed partial class DeliveryService
{
    async Task<Sent> RecordAsync(Job job, string kind, object body, string? text = null, CancellationToken? until = null)
    {
        var sent = await writes.RetryAsync(() =>
        {
            until?.ThrowIfCancellationRequested();
            return Handle.SendAdmittedAsync(new(kind, job.Id)
            {
                Re = job.Claim, Text = text, Body = body is string words ? words : JsonSerializer.Serialize(body, Wire),
            });
        }, until ?? closing.Token);
        // A reader may start before the watch catches up to this write.
        if (body is Requirement result) job.RecordProgram(result);
        return sent;
    }

    /// <summary>A call that asking again will not mend.</summary>
    sealed class GivenUp(string reason, string? code) : Exception(reason)
    {
        internal string? Code => code;
    }

    // As long as a landing waits for its destination.
    static readonly TimeSpan Patience = TimeSpan.FromMinutes(30);

    // A retry gets a fresh key only after the preceding call failed. The same sequence
    // of keys rejoins outstanding takes and their answers after a reader replacement.
    // Each failure waits longer than the last. Copies says when its refusals settle the matter, and Patience bounds the
    // rest. A debt (a copy to return, a group to end) has nobody else to pay it, so it is owed until it is paid.
    async Task<T> OwedAsync<T>(Job job, string operation, Func<int, Task<T>> call, CancellationToken ct,
        Func<int, string>? copyKey = null, bool debt = false)
    {
        var began = writes.Clock.GetTimestamp();
        var (failures, alike) = (0, 0);
        string? last = null;
        for (var attempt = job.Retries.GetValueOrDefault(operation); ; attempt++)
        {
            // A stop during detachment still owes withdrawal. Rejoin only a recorded
            // send with the cancelled token, collecting any handoff that won.
            if (ct.IsCancellationRequested && (copyKey is null || !sentCopies.Contains(copyKey(attempt))))
                ct.ThrowIfCancellationRequested();
            try { return await call(attempt); }
            catch (Exception e) when (e is not ObjectDisposedException)
            {
                ct.ThrowIfCancellationRequested();
                var refused = e as CopyRefusedException;
                alike = failures++ > 0 && last == refused?.Code ? alike + 1 : 1;
                last = refused?.Code;
                if (!debt && (refused?.Settles(alike) == true || writes.Clock.GetElapsedTime(began) >= Patience))
                    throw new GivenUp(e.Message, last);
                await RecordAsync(job, Retrying, operation, e.Message);
                await Task.Delay(writes.Pause(failures), writes.Clock, ct);
            }
        }
    }

    async Task CarryAsync(Job job)
    {
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(job.Stop.Token, closing.Token);
        var ct = lifetime.Token;
        var source = job.Source;
        var ask = new CopyRequest(source.Folder, job.Id, source.Branch);
        try
        {
            // Neither the writer nor another try can mend this, so the person sees it with the reason.
            try { await DeliverAsync(); }
            catch (GivenUp e)
            {
                if (job.Landing is not null) await UnlaunchedAsync(job, "blocked", e.Message, ct);
                else await RecordAsync(job, Finished, "blocked", e.Message, ct);
            }
        }
        catch (OperationCanceledException) when (job.Stop.IsCancellationRequested && !closing.IsCancellationRequested)
        {
            if (job.LandCall is { } key)
            {
                await writes.RetryAsync(() =>
                {
                    using var unit = Handle.BeginUnit();
                    unit.Withdraw(key);
                    return unit.CommitAsync();
                }, closing.Token);
                if (key.StartsWith(CopiesService.Prepare + "/", StringComparison.Ordinal))
                    await OwedAsync(job, CopiesService.Settled, _ =>
                        copies.SettledAsync(source.Lease, writes.Deadline, closing.Token), closing.Token, debt: true);
            }
            if (job.Landing is { } landing)
                await ConcludeAsync(job, landing with { State = "stopped" }, "stopped", null, closing.Token);
            else await RecordAsync(job, Finished, "stopped", job.Candidate is null
                ? "Candidate selection interrupted. Checks were not run." : null);
        }
        finally { job.Destination?.Dispose(); }

        async Task DeliverAsync()
        {
            if (job.Candidate is not { } candidate)
            {
                string Key(int n) => $"{job.Claim}/{n}";
                var pin = await OwedAsync(job, CopiesService.Candidate, async n =>
                {
                    var reply = await copies.CandidateAsync(ask, source.Line, Key(n), writes.Deadline, ct, source.Lease);
                    return reply is { Commit.Length: > 0, Tree.Length: > 0, Head.Length: > 0 }
                        ? reply : throw new CopyRefusedException("Expected a candidate commit, tree and destination head.");
                }, ct, n => CopyClient.RequestKey(CopiesService.Candidate, Key(n)));
                if (source.Expected is { } expected && expected != pin.Commit)
                {
                    await ConcludeAsync(job, new("stale", source.Line, pin.Commit, pin.Head, null, [],
                        $"Expected {expected}, found {pin.Commit}."), "blocked", $"The task branch moved from {expected} to {pin.Commit}.", ct);
                    return;
                }
                Declaration rules;
                try { rules = Declaration.Parse(pin.Declaration); }
                catch (Exception e) when (e is JsonException or DeclarationRefused)
                {
                    await RecordAsync(job, Finished, "blocked", $"daoris.json at {pin.Head}: {e.Message}", ct);
                    return;
                }
                if (await IncompleteAsync(job, pin, rules.Tries, ct)) return;
                candidate = new(pin.Commit, pin.Tree, pin.Head, rules.Checks, rules.Tries, rules.Land, rules.Rules, Disabled: job.Disabled(rules))
                    { Untracked = pin.Left?.Untracked };
                job.Pin(candidate, (await RecordAsync(job, Pinned, candidate)).Seq);
            }
            if (job.Landing?.State == "running")
            {
                await LandAsync(job, ask, [], ct);
                return;
            }
            while (await RequirementsAsync(job, ask, ct) is { } passed)
            {
                if (job.Candidate!.Hold is null) await LandAsync(job, ask, passed, ct);
                else if (await ReadyAsync(job, ask, ct) is { } moved)
                {
                    // The line asks for something else now. What already passed on this commit still counts.
                    job.Pin(moved, (await RecordAsync(job, Pinned, moved)).Seq);
                    continue;
                }
                return;
            }
        }
    }

    // Only the branch is checked and landed, so work left outside it goes back before anything runs. A writer is told once of each untracked
    // file: it may be scratch, and leaving it again says so. A press lands the commit the person saw, so nobody is sent to change it. A branch with
    // nothing on it and nothing beside it is no failure: the request needed no change here, and what the writer handed back is its answer (note 209).
    async Task<bool> IncompleteAsync(Job job, CandidateSource pin, int tries, CancellationToken ct)
    {
        if (pin.Left is not { } left) return false;
        var pressed = job.Source.Expected is not null;
        var untold = pressed ? [] : left.Untracked.Except(job.Told).Except(job.Source.Named ?? []).ToArray();
        var outside = left.Elsewhere is not null || left.Changed.Count > 0 || untold.Length > 0;
        if (!outside && !left.Empty) return false;
        var branch = job.Source.Branch;
        if (!outside && !pressed)
        {
            await ConcludeAsync(job, null, "unchanged", $"{branch} has no change of its own, so nothing was checked or landed.", ct, untracked: left.Untracked);
            return true;
        }
        var notes = new List<string>();
        if (left.Elsewhere is { } other)
            notes.Add($"The checkout is on {(other == "HEAD" ? "no branch" : other)}, but only {branch} is submitted.");
        if (left.Changed.Count > 0) notes.Add($"Changed but not committed: {Listed(left.Changed)}");
        if (untold.Length > 0) notes.Add($"Not tracked by Git: {Listed(untold)}");
        if (left.Empty) notes.Add($"{branch} has no commit of its own.");
        if (outside && !pressed) notes.Add($"Commit what belongs to the work on {branch}. Remove what does not, or name it in the repository's .gitignore."
            + " An untracked file you leave again stays out of the delivery.");
        notes.Add($"Attempt {job.Attempt} at {pin.Commit}: nothing was checked or landed.");
        // Without anything to commit there is nothing a writer was only asked to finish.
        await ConcludeAsync(job, null, outside && !pressed && job.Attempt < tries ? "fix" : "blocked", string.Join('\n', notes), ct,
            untracked: pressed ? null : left.Untracked);
        return true;
    }

    static string Listed(IReadOnlyList<string> paths) =>
        string.Join(", ", paths.Take(40)) + (paths.Count > 40 ? $" and {paths.Count - 40} more" : "");

    static string? LeftOutOf(Selection candidate) => candidate.Untracked is { Count: > 0 } paths
        ? $"Not part of {candidate.Commit}, left untracked in its checkout: {Listed(paths)}" : null;

    async Task<Requirement[]?> RequirementsAsync(Job job, CopyRequest ask, CancellationToken ct)
    {
        var candidate = job.Candidate!;
        var groups = candidate.Checks.Index().GroupBy(item => item.Item.Name);
        var results = (await Task.WhenAll(groups.Select(group => ProveAsync(job, candidate, ask, group, ct))))
            .SelectMany(group => group).ToArray();
        ct.ThrowIfCancellationRequested();
        var errors = results.Where(r => r.State != "passed").ToArray();
        if (errors.Length == 0) return results;
        // Giving the work up is someone's choice, so at the last attempt it only stops going on by itself.
        var fix = errors.Any(r => r.State != "notRun") && job.Attempt < candidate.Tries;
        var decision = fix ? "fix" : "blocked";
        var findings = (fix ? "" : Reason(job, errors) + "\n") + $"Attempt {job.Attempt} at {candidate.Commit}\n" + string.Join("\n", errors.Select(Findings));
        if (candidate.Replay is null) await ConcludeAsync(job, null, decision, findings, ct, errors);
        else await UnlaunchedAsync(job, decision, findings, ct, errors);
        return null;
    }

    // What is left with the person opens with why, in a line the board can show by itself. What it was found on follows.
    static string Reason(Job job, Requirement[] errors)
    {
        static string Names(IEnumerable<Requirement> checks) => string.Join(", ", checks.Select(r => r.Check.Name).Distinct());
        var failed = errors.Where(r => r.State != "notRun").ToArray();
        return failed.Length > 0 ? $"{Names(failed)} did not pass in {job.Attempt} {(job.Attempt == 1 ? "attempt" : "attempts")}."
            : $"{Names(errors)} could not run: {errors[0].Reason?.Split('\n')[0]}";
    }

    static string Findings(Requirement r) => r.Review is { } review
        ? $"{r.Check.Name} ({r.Check.Role}, {r.Check.Scope}) [session:{review.Session}] {review.Verdict}\n{review.Findings}"
        : $"{r.Check.Name} ({r.Check.Run ?? r.Check.Scope}): {r.Reason}\n{string.Join('\n', (r.Output ?? "").Split('\n').TakeLast(40))}";

    // A check cut short is taken again on a fresh proof: a reading up to four times, a program once more, since one that
    // outlasts its time twice needs mending. A restart says nothing about a program and is not counted.
    const int Readings = 4, Runs = 2;

    // Only sibling scopes share a constraint. The next must know the family
    // that actually read the previous scope, even after a change of model.
    async Task<List<Requirement>> ProveAsync(Job job, Selection candidate, CopyRequest ask,
        IEnumerable<(int Index, Check Item)> group, CancellationToken ct)
    {
        var results = new List<Requirement>();
        foreach (var (index, check) in group)
        {
            var attempt = job.Proofs[check.Key];
            var pending = new Requirement(candidate.Commit, candidate.Tree, check, "pending", Round: attempt.Round);
            var readers = new Readers(job.Source, results);
            while (true)
            {
                var restarted = attempt.Result is { State: "running" };
                var result = await TryProofAsync(job, ask, pending, index, attempt, readers, ct);
                if (!result.Interrupted || ct.IsCancellationRequested) { results.Add(result); break; }
                if (check.Role is not null || !restarted)
                {
                    if (pending.Round >= (check.Role is null ? Runs : Readings))
                    {
                        // A program's own output already says how it ended.
                        results.Add(check.Role is null ? result : await ResultAsync(job, pending with { State = "notRun",
                            Reason = $"No valid verdict after four attempts. {result.Reason}" }));
                        break;
                    }
                    pending = pending with { Round = pending.Round + 1 };
                }
                attempt = new((await RecordAsync(job, Checked, pending)).Seq, pending.Round);
            }
        }
        return results;
    }

    async Task<Requirement> TryProofAsync(Job job, CopyRequest ask, Requirement pending, int index, Proof attempt, Readers readers, CancellationToken ct)
    {
        var check = pending.Check;
        var prior = attempt.Result;
        // Copies sweeps consumer leases at kernel open. A reader replacement
        // on the same kernel can still use a proof that never launched.
        var proof = attempt.Owner == Handle.Consumer || prior is not null ? attempt.Lease : null;
        var key = $"{attempt.After}/{index}";
        try
        {
            if (attempt.Group is { } group) await EndAsync(job, group);
            if (prior is { State: not "running" }) return prior;
            if (prior is not null)
            {
                if (attempt.Reading) await job.Readers[proof!.Id].Task.WaitAsync(closing.Token);
                // A committed launch without a result is uncertain. Never run it twice.
                return await ResultAsync(job, pending with
                    { State = "notRun", Reason = "Interrupted during launch or execution.", Interrupted = true });
            }
            if (check.Role is null && job.Candidate!.Replay is null && evidence.TryGetValue(KeyOf(job.Id, pending), out var known))
                return await ReuseAsync(job, known, "sameProgram", ct);

            if (proof is null)
            {
                string Key(int n) => $"{key}/{Handle.Consumer}/{n}";
                proof = await OwedAsync(job, $"{CopiesService.Proof}/{key}", async n =>
                {
                    var lease = await copies.ProofAsync(ask, pending.Commit, Key(n), writes.Deadline, ct);
                    if (lease is not { Branch: null, Id.Length: > 0, Path.Length: > 0 } ||
                        lease.Commit != pending.Commit || lease.Repository != ask.Repository ||
                        lease.Task != ask.Task || lease.Source != ask.Branch)
                        throw new CopyRefusedException("Expected a detached proof of the candidate.");
                    return lease;
                }, ct, n => CopyClient.RequestKey(CopiesService.Proof, Key(n)));
                await RecordAsync(job, Held, proof, check.Key);
            }
            if (check.Role is null) return await RunProgramAsync(job, proof.Path, pending, ct);
            try { return await ReadAsync(job, proof, pending, readers, ct); }
            catch (RecordWrites.Expired e)
            {
                return await ResultAsync(job, pending with { State = "notRun", Reason = e.Message, Interrupted = true });
            }
        }
        catch (OperationCanceledException) when (job.Stop.IsCancellationRequested && !closing.IsCancellationRequested)
        {
            return await ResultAsync(job, pending with { State = "notRun", Reason = "Stopped by the person.", Interrupted = true });
        }
        catch (GivenUp e)
        {
            // The task's own checkout passed the same set-up, so the candidate is the first place to look.
            return await ResultAsync(job, pending with { State = e.Code == CopyRefusedException.Setup ? "failed" : "notRun", Reason = e.Message });
        }
        finally
        {
            // Withdrawal cancels work, never the debt for a successful hand-off.
            if (proof is not null)
                await OwedAsync(job, $"{CopiesService.Return}/{key}",
                    n => copies.ReturnAsync(proof.Id, writes.Deadline, closing.Token, $"{key}/{n}"), closing.Token, debt: true);
        }
    }

    // The source evidence stays intact, even across several successive replays.
    async Task<Requirement> ReuseAsync(Job job, Requirement source, string reason, CancellationToken ct)
    {
        var pin = job.Candidate!;
        var reuse = source with { CarriedTo = new(pin.Commit, pin.Tree, reason) };
        await RecordAsync(job, Checked, reuse, until: ct);
        return reuse;
    }

    async Task<Requirement> ResultAsync(Job job, Requirement result)
    {
        await RecordAsync(job, Checked, result);
        return result;
    }
}
