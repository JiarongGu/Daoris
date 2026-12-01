using Daoris.Copies;
using Daoris.Kernel;

namespace Daoris.Delivery;

/// <summary>Land: one at a time per line, under its lease. A line that moved since the gates ran is proved again as merged; a conflict goes
/// back to the builder to rebase, and waits on the owner only once those tries are spent.</summary>
public sealed partial class Delivery
{
    /// <summary>How many times a run's landing conflict is sent back to its builder before the owner is the party.</summary>
    const int RebaseTries = 2;

    /// <summary>How many times the line may move under one landing, each time proved again, before the run waits for the next look.</summary>
    const int MovedTries = 5;

    /// <summary>The key a gate's pass on a merge result is kept under, apart from its pass on the candidate: a pass on one never stands for the other.</summary>
    const string MergedGate = "merge:";

    async Task LandAsync(string id, RunState run, CancellationToken ct)
    {
        var repo = new RepoId(run.Taken.Repo);
        var line = run.Taken.Line;
        var kind = LandKind(repo.Value, line);
        var asked = run.Candidate!.Commit;
        if (run.Block is null && options.Leases.Of(kind).Count > 0) Block(id, new Blocked(Step.Land, "lease", "", []));   // when the wait begins
        await using var lease = await options.Leases.TakeAsync(kind, 1, id, run.Taken.Quest, id, ct);

        // What a restart, a stop or a new submit did while this look waited: only the candidate that was judged ready goes on.
        run = Fold(id);
        if (run.Candidate?.Commit != asked || Judgement.Of(run, Requirements(run)).Step != Step.Land) return;
        var declaration = Declaration.At(options.Locate(repo));
        var generated = declaration.Generated;
        Proof proof;
        for (var tries = 1; ; tries++)
        {
            proof = await options.Copies.IsOnAsync(repo, asked, line, ct, generated);
            if (proof.Answer == Landing.Unknown)
            {
                if (proof.ConflictPaths.Count == 0) Block(id, new Blocked(Step.Land, "git", proof.How, []));
                else Conflicted(id, asked, line, proof.LineTip, proof.ConflictPaths);
                return;
            }
            if (proof.Answer == Landing.Landed) break;
            if (await ProvedAsMergedAsync(id, run, declaration, ct) is not { } proved) return;
            if (!Standing(id, asked)) return;   // the last look before the line is written: a stop or a new submit since the gates ended
            try { await options.Copies.MergeToLineAsync(repo, asked, line, CancellationToken.None, generated, proved.LineTip); }   // only the tree the gates saw: a moved line is proved again
            catch (CopyRefusedException e) when (e.Reason.Key == CopyRefusedException.Moved && tries < MovedTries)
            {
                continue;
            }
            proof = await options.Copies.IsOnAsync(repo, asked, line, ct, generated);
            if (proof.Answer != Landing.Landed)
            {
                Block(id, new Blocked(Step.Land, "git", $"the line does not hold the candidate after the merge ({proof.How})", []));
                return;
            }
            break;
        }
        if (declaration.Push)   // only after the proof; a landing cut off before its push pushes now
        {
            try { await options.Copies.PushAsync(repo, line, ct); }
            catch (CopyRefusedException e)
            {
                Block(id, new Blocked(Step.Land, "push", e.Message, []));
                return;
            }
        }
        Append(id, new Landed(proof.LineTip));
    }

    /// <summary>Whether the run still stands at the candidate that was judged ready: not stopped, no other candidate submitted.</summary>
    bool Standing(string id, string asked) => Fold(id) is { Stopped: null } now && now.Candidate?.Commit == asked;

    /// <summary>Whether the candidate may land: the gates passed on its own tree, and where the line moved so that the merge makes another tree,
    /// they pass on that tree too, in a copy of its own. A red there sends the run back to Build; a gate that gives no answer waits for the next look.
    /// Returns the merge result proved, whose line tip is the one it must land on; null where nothing may land now.</summary>
    async Task<MergeResult?> ProvedAsMergedAsync(string id, RunState run, Declaration declaration, CancellationToken ct)
    {
        var repo = new RepoId(run.Taken.Repo);
        var asked = run.Candidate!;
        var merged = await options.Copies.MergeResultAsync(repo, asked.Commit, run.Taken.Line, ct, declaration.Generated);
        if (merged.Commit.Length == 0) { Conflicted(id, asked.Commit, run.Taken.Line, merged.LineTip, merged.ConflictPaths); return null; }
        if (merged.Tree == asked.Tree) return merged;   // the line's moves are in the candidate already, or the candidate is on its tip

        await using var copy = new ProveCopy(options.Copies, repo, "prove/" + id, id + ":merge");
        foreach (var gate in declaration.Gates)
        {
            if (run.Kept.TryGetValue(MergedGate + gate.Name, out var kept) && kept.Key == merged.Tree) continue;
            var span = TimeSpan.FromMinutes(gate.Minutes ?? DefaultGateMinutes);
            await using var place = gate.Heavy ? await options.Leases.TakeAsync("heavy", options.HeavyPlaces, id, $"gate {gate.Name} as merged", $"{id}:{gate.Name}", ct) : null;
            var path = await copy.PathAsync(merged.Commit, ct);
            Result result;
            try { result = await RunGateAsync(id, gate, path, merged.Tree, span * options.Minute.TotalMinutes, ct); }
            catch (Exception e) when (e is not OperationCanceledException) { result = new Result(Outcome.Broken, e.Message, null); }
            lock (sync)   // the check and the append are one step: a stop or a submit cannot come between them
            {
                var now = Fold(id);
                if (now.Stopped is not null || now.Candidate?.Commit != asked.Commit) return null;
                if (result.Outcome == Outcome.Pass) Append(id, new Answered(MergedGate + gate.Name, Outcome.Pass, null, merged.Tree, null, asked.Commit));
                else if (result.Outcome == Outcome.Red)
                    Append(id, new Red(gate.Name, $"{gate.Name} fails on the merge with '{run.Taken.Line}' (at {merged.LineTip[..8]}), though it passed on the change alone:\n{result.Findings}", asked.Commit));
                else Block(id, new Blocked(Step.Land, "fault", $"{gate.Name} gave no answer on the merge with '{run.Taken.Line}': {result.Outcome}", []));
            }
            if (result.Outcome != Outcome.Pass) return null;
            run = Fold(id);
        }
        return merged;
    }

    /// <summary>A landing conflict: sent back to the builder as a red naming the paths and where the line stands, to rebase onto and submit
    /// again, until the tries are spent; then the run waits on the owner.</summary>
    void Conflicted(string id, string asked, string line, string tip, IReadOnlyList<string> paths)
    {
        if (Log(id).Read().Count(e => e.Fact is Red { Requirement: "conflict" }) >= RebaseTries)
        {
            Block(id, new Blocked(Step.Land, "conflict", $"the change still conflicts with '{line}'", paths));
            return;
        }
        var files = string.Join(", ", paths.Select(p => $"`{p}`"));
        Append(id, new Red("conflict", $"The change conflicts with '{line}' in {files}. The line is at {tip[..Math.Min(8, tip.Length)]} now: rebase your work onto it, resolve these files and submit again.", asked));
    }
}
