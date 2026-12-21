using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Daoris.Copies;
using Daoris.Hal.Protocol;

namespace Daoris.Delivery;

public sealed partial class DeliveryService
{
    // The task outcome and its terminal proof are one fact pair. A crash
    // cannot turn a failed merged-tree check into an unanswered landing.
    async Task ConcludeAsync(Job job, LandingProof? proof, string outcome, string? notes, CancellationToken ct,
        Requirement[]? errors = null)
    {
        var attrs = errors is null ? Kernel.Attrs.None :
            Kernel.Attrs.None.With("checks", JsonSerializer.Serialize(errors.Select(r => r.Check), Wire));
        await writes.RetryAsync(async () =>
        {
            ct.ThrowIfCancellationRequested();
            using var unit = Handle.BeginUnit();
            if (proof is not null) unit.Send(new(Landing, job.Id) { Re = job.Claim, Body = JsonSerializer.Serialize(proof, Wire) });
            unit.Send(new(Finished, job.Id) { Re = job.Claim, Body = outcome, Text = notes, Attrs = attrs });
            var sent = await unit.CommitAsync();
            if (sent.Any(s => s.Verdict != Kernel.Verdict.Admitted)) throw new InvalidOperationException("Could not record the delivery outcome.");
        }, ct);
    }

    Task UnlaunchedAsync(Job job, string outcome, string? notes, CancellationToken ct, Requirement[]? errors = null)
    {
        var candidate = job.Candidate!;
        return ConcludeAsync(job, new("notLanded", job.Source.Line, candidate.Commit, candidate.Head,
            candidate.Tree, [], notes), outcome, notes, ct, errors);
    }

    // A new key is essential here. Rejoining the original pin would answer
    // with the tip from before the checks.
    Task<CandidateSource> CurrentAsync(Job job, CopyRequest ask, CancellationToken ct) =>
        OwedAsync(job, CopiesService.Candidate, async _ =>
        {
            var latest = await copies.CandidateAsync(ask, job.Source.Line, Guid.NewGuid().ToString("N"), writes.Deadline, ct);
            return latest is { Commit.Length: > 0, Tree.Length: > 0, Head.Length: > 0 } ? latest :
                throw new CopyRefusedException("Expected the current branch and line.");
        }, ct);

    Task StaleAsync(Job job, CandidateSource latest, CancellationToken ct)
    {
        var pin = job.Candidate!;
        var reason = $"The task or destination moved. Checked {pin.Commit} against {pin.Head}, found {latest.Commit} against {latest.Head}.";
        return ConcludeAsync(job, new("stale", job.Source.Line, pin.Commit, latest.Head, pin.Tree, [], reason), "stale", reason, ct);
    }

    async Task ReadyAsync(Job job, CopyRequest ask, CancellationToken ct)
    {
        var pin = job.Candidate!;
        var latest = await CurrentAsync(job, ask, ct);
        if (latest.Commit != pin.Commit || latest.Tree != pin.Tree || latest.Head != pin.Head)
            await StaleAsync(job, latest, ct);
        else if (job.Landing is not null) await UnlaunchedAsync(job, "readyToLand", null, ct);
        else await RecordAsync(job, Finished, "readyToLand", until: ct);
    }

    // Copies requires the main checkout. Its .git is shared across homes and worktrees.
    // The repository tool uses land.lock for main and borrows this hold only for the admitted command.
    async Task<IDisposable> ExcludeAsync(Submission source, string token, CancellationToken ct)
    {
        var directory = source.Folder.TrimEnd('/') + "/.git/daoris-checks";
        using var files = (await hal.OpenLeaseAsync(directory, writes.Deadline, write: true, cancel: ct)).OrThrow()
            ?? throw new IOException("Could not open the destination lock directory.");
        await files.CreateFolderAsync();
        var line = source.Line.ToUpperInvariant();
        var name = line == "MAIN" ? "land" : "land-" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(line)));
        var owner = JsonSerializer.SerializeToUtf8Bytes(new { pid = Environment.ProcessId, source.Branch, token }, Wire);
        return (await writes.RetryAsync(async () =>
        {
            ct.ThrowIfCancellationRequested();
            return await files.TryHoldAsync(name + ".lock", owner);
        }, ct, writes.Clock.GetUtcNow().AddMinutes(30), held => held is null))!;
    }

    async Task LandAsync(Job job, CopyRequest ask, Requirement[] passed, CancellationToken ct)
    {
        var source = job.Source;
        var candidate = job.Candidate!;
        var prior = job.Landing;
        Task Waiting(string? wait = null) =>
            RecordAsync(job, Landing, job.Landing = Fact("waiting") with { Wait = wait }, until: ct);
        if (prior is null || prior is { State: "waiting", Wait: not null }) await Waiting();
        var token = Guid.NewGuid().ToString("N");
        try
        {
            job.Destination = await ExcludeAsync(source, token, prior?.State == "running" ? closing.Token : ct);
        }
        catch (Exception e) when (e is HalFault or IOException or RecordWrites.Expired)
        {
            await UnlaunchedAsync(job, "blocked", $"Could not hold the destination. {e.Message}", ct);
            return;
        }

        async Task LandHeldAsync()
        {
            if (job.LandGroup is { } group) await EndAsync(job, group);
            if (prior?.State == "running")
            {
                await Witness("Interrupted during landing.");
                return;
            }

            for (var round = 0; round < 4; round++)
            {
                var rules = candidate.Rules;
                var line = candidate.Head;
                var command = candidate.Land;
                var disabled = candidate.Disabled;
                var checks = candidate.Checks;
                var tries = candidate.Tries;
                var prepared = await Prepare();
                if (prepared.State == "moved")
                {
                    var latest = await CurrentAsync(job, ask, ct);
                    if (latest.Commit != candidate.Commit || latest.Tree != candidate.Tree)
                    {
                        await StaleAsync(job, latest, ct);
                        return;
                    }
                    Declaration declaration;
                    try { declaration = Declaration.Parse(latest.Declaration); }
                    catch (Exception e) when (e is JsonException or DeclarationRefused)
                    {
                        await UnlaunchedAsync(job, "blocked", $"daoris.json at {latest.Head}: {e.Message}", ct);
                        return;
                    }
                    line = latest.Head;
                    checks = declaration.Checks;
                    rules = declaration.Rules;
                    tries = declaration.Tries;
                    command = declaration.Land;
                    disabled = job.Disabled(declaration);
                    prepared = disabled || command is null ? new("ready", line, latest.Commit, latest.Tree, []) : await Prepare();
                    if (prepared.State == "moved") continue;
                }
                if (prepared.State != "ready")
                {
                    await Finish(Fact(prepared.State, prepared));
                    return;
                }
                if (candidate.Head != line || candidate.Commit != prepared.Commit || candidate.Tree != prepared.Tree)
                {
                    candidate = new(prepared.Commit, prepared.Tree, line, checks, tries, command, rules,
                        prepared.Resolved ? [] : [.. passed.Where(r => r.Review is not null)], disabled,
                        Merged: prepared.Commit != candidate.Commit);
                    job.Pin(candidate, (await RecordAsync(job, Pinned, candidate, until: ct)).Seq);
                    await Waiting(candidate.Merged ? "mergedChecks" : "checks");
                    if (await RequirementsAsync(job, ask, ct) is not { } verified) return;
                    passed = verified;
                }
                if (disabled || command is null)
                {
                    await ReadyAsync(job, ask, ct);
                    return;
                }

                // Even an admission wait can make a proof stale. Only a durable
                // running fact crosses the launch boundary. Replay goes to proof.
                var started = false;
                CandidateSource? moved = null;
                async Task<bool> Launch(CancellationToken until)
                {
                    var now = await CurrentAsync(job, ask, until);
                    if (now.Commit != candidate.Commit || now.Tree != candidate.Tree || now.Head != line)
                    {
                        moved = now;
                        return false;
                    }
                    await RecordAsync(job, Landing, job.Landing = Fact("running"), until: until);
                    return started = true;
                }
                var check = new Check("delivery.land", command, 30);
                await Waiting("admission");
                Requirement result;
                try
                {
                    // Git's local receiver advances only the named line and updates a checked-out destination when it is clean.
                    string[] arguments = command == "git:local"
                        ? ["git", "push", "--no-recurse-submodules", "--receive-pack=git -c receive.denyCurrentBranch=updateInstead receive-pack",
                            $"--force-with-lease=refs/heads/{source.Line}:{line}", ".", $"{candidate.Commit}:refs/heads/{source.Line}"]
                        : [.. check.Arguments(), source.Branch, "--expected-candidate", candidate.Commit,
                            "--expected-tree", candidate.Tree, "--expected-head", line, "--line", source.Line];
                    result = await RunProgramAsync(job, source.Folder, new(candidate.Commit, candidate.Tree, check, "pending"),
                        ct, Launch, arguments, token);
                }
                catch (OperationCanceledException) when (started && job.Stop.IsCancellationRequested && !closing.IsCancellationRequested)
                {
                    await Witness("Stopped during landing.");
                    return;
                }
                if (started)
                {
                    await Witness(result.Reason is null ? null : $"{result.Reason}\n{result.Output}".TrimEnd());
                    return;
                }
                ct.ThrowIfCancellationRequested();
                if (moved is not null)
                {
                    if (moved.Commit == candidate.Commit && moved.Tree == candidate.Tree) continue;
                    await StaleAsync(job, moved, ct);
                    return;
                }
                await Finish(Fact("unknown", reason: result.Reason));
                return;

                Task<LandResult> Prepare() => Call(CopiesService.Prepare, $"{job.PinSequence}/{round}/{line}", line, ct,
                    (key, token) => copies.PrepareAsync(source.Lease, candidate.Commit, line, rules, key, writes.Deadline, token));
            }
            await Finish(Fact("unknown", reason: "The task or destination moved during landing."));
        }
        await LandHeldAsync();

        Task<LandResult> Call(string kind, string phase, string line, CancellationToken until,
            Func<string, CancellationToken, Task<LandResult>> send) =>
            OwedAsync(job, $"{kind}/{phase}", async n =>
            {
                job.LandCall = $"{kind}/{phase}/{n}";
                var reply = await send($"{phase}/{n}", until);
                job.LandCall = null;
                var valid = reply is { Head.Length: > 0, Paths: not null } && reply.State switch
                {
                    "unknown" or "notLanded" => true,
                    "person" or "moved" => kind == CopiesService.Prepare,
                    "ready" => kind == CopiesService.Prepare && reply.Head == line &&
                        reply is { Commit.Length: > 0, Tree.Length: > 0 },
                    "landed" => reply.Commit == candidate.Commit && reply.Tree == candidate.Tree,
                    _ => false,
                };
                return valid ? reply : throw new CopyRefusedException("Incomplete landing evidence.");
            }, until, n => $"{kind}/{phase}/{n}");

        async Task Witness(string? diagnostic)
        {
            // Stopping the command cannot undo a change to the line. Keep the lock through proof and recording.
            var proof = await Call(CopiesService.Landed, $"{job.PinSequence}", candidate.Head, closing.Token,
                (key, token) => copies.LandedAsync(source.Lease, candidate.Commit, candidate.Head, key, writes.Deadline, token));
            await Finish(Fact(proof.State, proof, diagnostic), witnessed: true);
        }

        LandingProof Fact(string state, LandResult? result = null, string? reason = null) =>
            new(state, source.Line, candidate.Commit, result?.Head ?? candidate.Head, candidate.Tree,
                result?.Paths ?? [], string.Join('\n', new[] { result?.Reason, reason }.Where(s => s is not null)), result?.Proof);

        Task Finish(LandingProof fact, bool witnessed = false)
        {
            // A local receiver can refuse a dirty destination. Keep the proven draft for a land press.
            // Sending the same draft back to its writer cannot repair the destination.
            var held = witnessed && candidate.Land == "git:local" && fact.State == "notLanded" && fact.Head == candidate.Head;
            var outcome = fact.State is "landed" or "person" ? fact.State :
                witnessed && job.Stop.IsCancellationRequested ? "stopped" :
                held ? "readyToLand" : job.Attempt < candidate.Tries ? "fix" : "blocked";
            var notes = outcome == "landed" ? null :
                $"Landing {fact.Commit} on {fact.Line} at {fact.Head}: {fact.State}\n{fact.Reason}\n{string.Join('\n', fact.Paths)}".TrimEnd();
            return ConcludeAsync(job, fact, outcome, notes, witnessed ? closing.Token : ct);
        }
    }
}
