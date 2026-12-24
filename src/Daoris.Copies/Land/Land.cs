using System.Text;
using System.Text.Json;
using Daoris.Hal.Protocol;
using Daoris.Kernel;
using Daoris.Repositories;

namespace Daoris.Copies;

public sealed partial class CopiesService
{
    sealed record Target(string Commit, string Head, MergeRules? Rules);

    async Task<LandResult> LandAsync(Read read, CancellationToken ct)
    {
        var message = read.Message.Message;
        if (read.Sender is not { Parent: null } sender || sender.Attrs["service"] != Value.Of("delivery") ||
            !occupants.TryGetValue(message.Subject, out var held) || held.Kind != Held || !held.State.TaskOwned ||
            JsonSerializer.Deserialize<Target>(message.Body, Wire) is not { Commit.Length: > 0, Head.Length: > 0 } ask)
            throw new ArgumentException("Expected Delivery and a held task copy.");
        var state = held.State;
        var copy = state.Copy;
        var repo = copy.Repository;
        var commit = ask.Commit;
        var head = ask.Head;
        LandResult Result(string status, string reason, params string[] paths) =>
            new(status, head, commit, "", paths, reason);
        try
        {
            var tip = await repositories.ResolveAsync(repo, copy.Branch!, null, ct);
            head = await repositories.ResolveAsync(repo, copy.Source, null, ct);
            if (tip != commit) return Result(message.Kind == Prepare ? "moved" : "unknown", "The task branch moved.");
            if (message.Kind == Prepare)
            {
                if (head != ask.Head) return Result("moved", "The destination moved.");
                if (ask.Rules is not { } rules || rules.Invalid() is not null)
                    return Result("unknown", "Invalid merge rules.");
                var plan = await PrepareAsync(state, commit, head, rules, ct);
                if (plan.State == "ready")
                    await RecordAsync(Held, state with { Prepared = plan, Proven = null });
                if (plan.State == "landed")
                {
                    if (head != await repositories.ResolveAsync(repo, copy.Source, null, ct))
                        return Result("moved", "The destination moved during proof.");
                    await RecordAsync(Held, state with { Proven = commit, Prepared = null });
                }
                return plan;
            }
            // A later revert does not undo the fact that the exact prepared tip reached the line.
            if (state.Prepared is not { } prepared || prepared.Commit != commit || prepared.Head != ask.Head)
                return Result("unknown", "No matching prepared landing.");
            if (prepared.Tree == await Tree(repo, ask.Head, ct)) return Result("notLanded", "The candidate is empty.");
            var reachable = await repositories.AskAsync(repo, r => r.IsAncestorAsync(commit, head, ct), ct);
            if (!reachable)
            {
                // A squash or replay has no ancestry proof. Reconstruct the checked change from the old line.
                var (tree, conflicts) = await MergeAsync(repo, ask.Head, head, commit, ct);
                if (conflicts.Length > 0) return Result("unknown", "Conflicts comparing the landing.", conflicts);
                if (tree != await Tree(repo, head, ct)) return Result("notLanded", "The change would still add content.");
            }
            if (head != await repositories.ResolveAsync(repo, copy.Source, null, ct))
                return Result("unknown", "The destination moved during proof.");
            await RecordAsync(Held, state with { Proven = commit });
            return prepared with { State = "landed", Head = head, Proof = reachable ? "ancestry" : "content" };
        }
        catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException)
        {
            return Result("unknown", e.Message);
        }
    }

    Task<string> Tree(string repo, string commit, CancellationToken ct) =>
        repositories.AskAsync(repo, r => r.TreeAsync(commit, ct), ct);

    // Against its own base a change is the whole result. Only two that both moved are merged.
    async Task<(string Tree, string[] Conflicts)> MergeAsync(string repo, string basis, string head, string commit, CancellationToken ct) =>
        basis == head ? (await Tree(repo, commit, ct), []) : await new RepositoryChanges(git, repo).MergeAsync(basis, head, commit, ct);

    // Generated text is not merged line by line, so the line's entry stands wherever the line changed it. A path only the task
    // changed is the task's, even where Git reports a conflict on it: the line has no entry of its own to put against it.
    Task<(string Path, string Mode, string Id)?> EntryAsync(string repo, string revision, string path, CancellationToken ct) =>
        repositories.AskAsync(repo, r => r.EntryAsync(revision, path, ct), ct);

    async Task<bool> LineChangedAsync(string repo, string basis, string head, string path, CancellationToken ct) =>
        await EntryAsync(repo, basis, path, ct) != await EntryAsync(repo, head, path, ct);

    async Task<LandResult> PrepareAsync(Occupant state, string commit, string head, MergeRules rules, CancellationToken ct)
    {
        var copy = state.Copy;
        var repo = copy.Repository;
        var basis = await repositories.AskAsync(repo, r => r.MergeBaseAsync(head, commit, ct), ct)
            ?? throw new IOException("The task branch and the destination have no commit in common.");
        // A stop can lose the witness after the ref moved. A new, untouched copy
        // also starts on the line, but it has never contributed a change.
        if (basis == commit)
        {
            var original = state.Prepared?.Commit == commit ? state.Prepared.Head : copy.Commit;
            var candidate = await Tree(repo, commit, ct);
            return candidate == await Tree(repo, original, ct)
                ? new("notLanded", head, commit, candidate, [], "Nothing to land.")
                : new("landed", head, commit, candidate, [], Proof: "ancestry");
        }
        var (tree, conflicts) = await MergeAsync(repo, basis, head, commit, ct);
        // Git may carry an edit across a rename made only on the destination.
        var changes = (await repositories.AskAsync(repo, r => r.ChangesAsync(head, tree, false, ct), ct)).Select(c => c.Path).Union(conflicts).ToArray();
        var config = changes.Where(p => p.Equals("daoris.json", StringComparison.OrdinalIgnoreCase) ||
            p.Equals("daoris.lock", StringComparison.OrdinalIgnoreCase)).ToArray();
        if (config.Length > 0) return new("person", head, commit, "", config, "Configuration needs the person.");
        var overrides = new List<string>();
        var tasks = new HashSet<string>();
        foreach (var p in changes)
        {
            if (rules.Records.ContainsKey(p)) overrides.Add(p);
            else if (!rules.IsGenerated(p)) continue;
            else if (await LineChangedAsync(repo, basis, head, p, ct)) overrides.Add(p);
            else if (conflicts.Contains(p)) { overrides.Add(p); tasks.Add(p); }
        }
        var unresolved = conflicts.Except(overrides).ToList();
        if (overrides.Count > 0 && unresolved.Count == 0)
            tree = await ResolveAsync(copy, rules, [.. overrides], tasks, unresolved, basis, head, commit, tree, ct);
        if (unresolved.Count > 0) return new("unknown", head, commit, "", [.. unresolved], "Merge conflict.");
        if (tree == await Tree(repo, head, ct))
            return new("notLanded", head, commit, tree, [], "Nothing to land.");
        if (basis != head || tree != await Tree(repo, commit, ct))
        {
            // Advance only the task, keeping both parents and a clean builder checkout.
            // Checks and the repository command must see this same named commit.
            await trees.CheckAsync(copy with { Commit = commit }, state.Identity!, ct);
            // Delivery has already told the writer of any file left untracked. Only one in the way of the merge matters here.
            if ((await new Checkout(git, copy.Path).StatusAsync(Untracked.No, ct, overlook: true)).Count != 0)
                return new("unknown", head, commit, tree, [], "Commit changes before preparing the task branch.");
            var parent = commit;
            var prepared = await repositories.AddAsync(repo, Registration.Of(copy), r => r.AddCommitAsync(tree, [parent, head],
                "Prepare the checked tree for landing\n\nCo-Authored-By: Daoris <daoris@daoris.invalid>", Worktrees.By(writes.Clock), ct), ct);
            if (await trees.AdvanceAsync(copy, head, commit, prepared, ct) is { } latest)
                return new("moved", latest, commit, "", [], "The destination moved during preparation.");
            commit = prepared;
        }
        return new("ready", head, commit, tree, [], Resolved: conflicts.Length > 0);
    }

    // Resolve in a tree of its own. Never stage a conflict marker, edit the line
    // or ask Git to guess the identity of a record by its position.
    async Task<string> ResolveAsync(CopyLease copy, MergeRules rules, string[] paths, HashSet<string> tasks, List<string> unresolved,
        string basis, string head, string commit, string tree, CancellationToken ct)
    {
        var repo = copy.Repository;
        // None where the revision has no such file, or one too long to be a table a person reads.
        async Task<string?> Text(string revision, string path) => await EntryAsync(repo, revision, path, ct) is { } entry &&
            await repositories.AskAsync(repo, r => r.BlobAsync(entry.Id, 32 << 20, ct), ct) is { } bytes ? Encoding.UTF8.GetString(bytes) : null;
        Task<T> Add<T>(Func<IRepositoryLease, ValueTask<T>> add) => repositories.AddAsync(repo, Registration.Of(copy), add, ct);
        var entries = new List<(string, string?, string?)>();
        foreach (var path in paths)
        {
            var entry = await EntryAsync(repo, tasks.Contains(path) ? commit : head, path, ct);
            if (!rules.Records.TryGetValue(path, out var column)) entries.Add((path, entry?.Mode, entry?.Id));
            else if (entry is { Mode: "100644" or "100755" } && await Text(basis, path) is { } before && await Text(head, path) is { } line &&
                await Text(commit, path) is { } change && MergeRules.Rows(column, before, line, change) is { } rows)
                entries.Add((path, entry.Value.Mode, await Add(r => r.AddBlobAsync(Encoding.UTF8.GetBytes(rows), ct))));
            else unresolved.Add(path);
        }
        return unresolved.Count > 0 ? tree : await Add(r => r.AddTreeAsync(tree, entries, ct));
    }
}
