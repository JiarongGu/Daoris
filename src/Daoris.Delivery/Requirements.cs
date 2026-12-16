using System.Text.Json;
using Daoris.Copies;
using Daoris.Hal.Protocol;
using Daoris.Kernel;

namespace Daoris.Delivery;

public sealed partial class DeliveryService
{
    Task RecordAsync(Job job, string kind, object body, string? text = null) =>
        writes.RetryAsync(() => Handle.SendAdmittedAsync(new(kind, job.Id)
        {
            Re = job.Claim, Text = text, Body = body is string words ? words : JsonSerializer.Serialize(body, Wire),
        }), closing.Token);

    // A retry gets a fresh key only after the preceding call failed. The same sequence
    // of keys rejoins outstanding takes and their answers after a reader replacement.
    async Task<T> OwedAsync<T>(Job job, string operation, Func<int, Task<T>> call, CancellationToken ct)
    {
        for (var attempt = job.Retries.GetValueOrDefault(operation); ; attempt++)
        {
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
            if (job.Candidate is null)
            {
                var pin = await OwedAsync(job, CopiesService.Candidate, async n =>
                {
                    var reply = await copies.CandidateAsync(ask, source.Line, $"{job.Claim}/{n}", writes.Deadline, ct);
                    return reply is { Commit.Length: > 0, Tree.Length: > 0, Head.Length: > 0 }
                        ? reply : throw new CopyRefusedException("Expected a candidate commit, tree and destination head.");
                }, ct);
                Declaration rules;
                try { rules = Declaration.Parse(pin.Declaration); }
                catch (Exception e) when (e is JsonException or DeclarationRefused)
                {
                    await RecordAsync(job, Finished, "blocked", $"daoris.json at {pin.Head}: {e.Message}");
                    return;
                }
                job.Candidate = new(pin.Commit, pin.Tree, pin.Head, rules.Checks, rules.Tries);
                await RecordAsync(job, Pinned, job.Candidate);
            }
            var candidate = job.Candidate;
            var results = await Task.WhenAll(candidate.Checks.Select((check, i) => ProveAsync(job, candidate, ask, check, i, ct)));
            ct.ThrowIfCancellationRequested();
            var errors = results.Where(r => r.State != "passed").ToArray();
            var decision = errors.Length == 0 ? "readyToLand" :
                errors.All(r => r.State == "notRun") ? "blocked" :
                job.Attempt < candidate.Tries ? "fix" : "abandoned";
            var findings = errors.Length == 0 ? null :
                $"Attempt {job.Attempt} at {candidate.Commit}\n" + string.Join("\n", errors.Select(r =>
                    $"{r.Check.Name} ({r.Check.Run}): {r.Reason}\n{string.Join('\n', (r.Output ?? "").Split('\n').TakeLast(40))}"));
            await RecordAsync(job, Finished, decision, findings);
        }
        catch (OperationCanceledException) when (job.Stop.IsCancellationRequested && !closing.IsCancellationRequested)
        {
            await RecordAsync(job, Finished, "stopped");
        }
    }

    async Task<Requirement> ProveAsync(Job job, Candidate candidate, CopyRequest ask, Check check, int index, CancellationToken ct)
    {
        var key = (job.Id, candidate.Commit, candidate.Tree, check);
        var prior = job.Results.GetValueOrDefault(check.Name);
        var (proof, owner) = job.Held.GetValueOrDefault(check.Name);
        // Copies sweeps consumer leases at kernel open. A reader replacement
        // on the same kernel can still use a proof that never launched.
        if (owner != Handle.Consumer && prior is null) proof = null;
        var pending = new Requirement(candidate.Commit, candidate.Tree, check, "pending");
        try
        {
            if (job.Groups.TryGetValue(check.Name, out var group)) await EndAsync(job, group);
            if (prior is { State: not "running" }) return prior;
            if (prior is not null)
            {
                // A committed launch without a result is uncertain. Never run it twice.
                return await ResultAsync(job, pending with
                    { State = "notRun", Reason = "Interrupted during launch or execution.", Interrupted = true });
            }
            if (evidence.TryGetValue(key, out var known)) return await ResultAsync(job, known);

            if (proof is null)
            {
                var operation = $"{CopiesService.Proof}/{index}";
                string Key(int n) => $"{job.Claim}/{index}/{Handle.Consumer}/{n}";
                // A stop during detachment may have lost the race with Copies.
                // Rejoin only a recorded send. Its cancellation withdraws an open take.
                var last = job.Retries.GetValueOrDefault(operation);
                if (ct.IsCancellationRequested && sentProofs.Contains($"{CopiesService.Proof}/{Key(last)}"))
                    proof = await copies.ProofAsync(ask, candidate.Commit, Key(last), writes.Deadline, ct);
                proof ??= await OwedAsync(job, operation, async n =>
                {
                    var lease = await copies.ProofAsync(ask, candidate.Commit, Key(n), writes.Deadline, ct);
                    if (lease is not { Branch: null, Id.Length: > 0, Path.Length: > 0 } ||
                        lease.Commit != candidate.Commit || lease.Repository != ask.Repository ||
                        lease.Task != ask.Task || lease.Source != ask.Branch)
                        throw new CopyRefusedException("Expected a detached proof of the candidate.");
                    return lease;
                }, ct);
                await RecordAsync(job, Held, proof, check.Name);
            }
            return await RunCheckAsync(job, proof, pending, ct);
        }
        catch (OperationCanceledException) when (job.Stop.IsCancellationRequested && !closing.IsCancellationRequested)
        {
            return await ResultAsync(job, pending with { State = "notRun", Reason = "Stopped by the person." });
        }
        finally
        {
            // Withdrawal cancels work, never the debt for a successful hand-off.
            if (proof is not null)
                await OwedAsync(job, $"{CopiesService.Return}/{index}", async n =>
                {
                    var report = await copies.ReturnAsync(proof.Id, writes.Deadline, closing.Token, $"{job.Claim}/{index}/{n}");
                    return report?.Id == proof.Id ? report : throw new CopyRefusedException("Wrong proof returned.");
                }, closing.Token);
        }
    }

    async Task<Requirement> ResultAsync(Job job, Requirement result)
    {
        await RecordAsync(job, Checked, result);
        return result;
    }
}
