using System.Text.Json;
using Daoris.Copies;
using Daoris.Hal.Protocol;
using Daoris.Kernel;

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

    // A retry gets a fresh key only after the preceding call failed. The same sequence
    // of keys rejoins outstanding takes and their answers after a reader replacement.
    async Task<T> OwedAsync<T>(Job job, string operation, Func<int, Task<T>> call, CancellationToken ct,
        Func<int, string>? copyKey = null)
    {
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
                await RecordAsync(job, Retrying, operation, e.Message);
                await Task.Delay(writes.Backoff, writes.Clock, ct);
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
            if (job.Candidate is not { } candidate)
            {
                string Key(int n) => $"{job.Claim}/{n}";
                var pin = await OwedAsync(job, CopiesService.Candidate, async n =>
                {
                    var reply = await copies.CandidateAsync(ask, source.Line, Key(n), writes.Deadline, ct);
                    return reply is { Commit.Length: > 0, Tree.Length: > 0, Head.Length: > 0 }
                        ? reply : throw new CopyRefusedException("Expected a candidate commit, tree and destination head.");
                }, ct, n => $"{CopiesService.Candidate}/{Key(n)}");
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
                candidate = new(pin.Commit, pin.Tree, pin.Head, rules.Checks, rules.Tries, rules.Land, rules.Rules, Disabled: job.Disabled(rules));
                job.Pin(candidate, (await RecordAsync(job, Pinned, candidate)).Seq);
            }
            if (job.Landing?.State == "running")
                await LandAsync(job, ask, [], ct);
            else if (await RequirementsAsync(job, ask, ct) is { } passed)
            {
                if (candidate.Hold is not null) await ReadyAsync(job, ask, ct);
                else await LandAsync(job, ask, passed, ct);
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
                        copies.SettledAsync(source.Lease, writes.Deadline, closing.Token), closing.Token);
            }
            if (job.Landing is { } landing)
                await ConcludeAsync(job, landing with { State = "stopped" }, "stopped", null, closing.Token);
            else await RecordAsync(job, Finished, "stopped", job.Candidate is null
                ? "Candidate selection interrupted. Checks were not run." : null);
        }
        finally { job.Destination?.Dispose(); }
    }

    async Task<Requirement[]?> RequirementsAsync(Job job, CopyRequest ask, CancellationToken ct)
    {
        var candidate = job.Candidate!;
        var groups = candidate.Checks.Index().GroupBy(item => item.Item.Name);
        var results = (await Task.WhenAll(groups.Select(group => ProveAsync(job, candidate, ask, group, ct))))
            .SelectMany(group => group).ToArray();
        ct.ThrowIfCancellationRequested();
        var errors = results.Where(r => r.State != "passed").ToArray();
        if (errors.Length == 0) return results;
        var decision = errors.All(r => r.State == "notRun") ? "blocked" :
            job.Attempt < candidate.Tries ? "fix" : candidate.Replay is null ? "abandoned" : "blocked";
        var findings = $"Attempt {job.Attempt} at {candidate.Commit}\n" + string.Join("\n", errors.Select(Findings));
        if (candidate.Replay is null) await ConcludeAsync(job, null, decision, findings, ct, errors);
        else await UnlaunchedAsync(job, decision, findings, ct, errors);
        return null;
    }

    static string Findings(Requirement r) => r.Review is { } review
        ? $"{r.Check.Name} ({r.Check.Role}, {r.Check.Scope}) [session:{review.Session}] {review.Verdict}\n{review.Findings}"
        : $"{r.Check.Name} ({r.Check.Run ?? r.Check.Scope}): {r.Reason}\n{string.Join('\n', (r.Output ?? "").Split('\n').TakeLast(40))}";

    // Only sibling scopes share a constraint. The next must know the family
    // that actually read the previous scope, even after a change of model.
    async Task<List<Requirement>> ProveAsync(Job job, Candidate candidate, CopyRequest ask,
        IEnumerable<(int Index, Check Item)> group, CancellationToken ct)
    {
        var results = new List<Requirement>();
        foreach (var (index, check) in group)
        {
            var attempt = job.Proofs[check.Key];
            var pending = new Requirement(candidate.Commit, candidate.Tree, check, "pending", Round: attempt.Round);
            var readers = new Readers(job.Source.Session, results);
            while (true)
            {
                var result = await TryProofAsync(job, ask, pending, index, attempt, readers, ct);
                if (!result.Interrupted || ct.IsCancellationRequested) { results.Add(result); break; }
                if (check.Role is not null)
                {
                    if (pending.Round == 4)
                    {
                        results.Add(await ResultAsync(job, pending with { State = "notRun",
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
                }, ct, n => $"{CopiesService.Proof}/{Key(n)}");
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
        finally
        {
            // Withdrawal cancels work, never the debt for a successful hand-off.
            if (proof is not null)
                await OwedAsync(job, $"{CopiesService.Return}/{key}", async n =>
                {
                    var report = await copies.ReturnAsync(proof.Id, writes.Deadline, closing.Token, $"{key}/{n}");
                    return report?.Id == proof.Id ? report : throw new CopyRefusedException("Wrong proof returned.");
                }, closing.Token);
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
