using System.Text.Json;
using Daoris.Kernel;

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
            var tip = await trees.ResolveAsync(repo, copy.Branch!, null, ct);
            head = await trees.ResolveAsync(repo, copy.Source, null, ct);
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
                    if (head != await trees.ResolveAsync(repo, copy.Source, null, ct))
                        return Result("moved", "The destination moved during proof.");
                    await RecordAsync(Held, state with { Proven = commit, Prepared = null });
                }
                return plan;
            }
            // A later revert does not undo the fact that the exact prepared tip reached the line.
            if (state.Prepared is not { } prepared || prepared.Commit != commit || prepared.Head != ask.Head)
                return Result("unknown", "No matching prepared landing.");
            if (prepared.Tree == await Tree(repo, ask.Head, ct)) return Result("notLanded", "The candidate is empty.");
            var reachable = await programs.Matches(repo, ct, "merge-base", "--is-ancestor", commit, head);
            if (!reachable)
            {
                // A squash or replay has no ancestry proof. Reconstruct the checked change from the old line.
                var (tree, conflicts) = await MergeAsync(repo, ask.Head, head, commit, ct);
                if (conflicts.Length > 0) return Result("unknown", "Conflicts comparing the landing.", conflicts);
                if (tree != await Tree(repo, head, ct)) return Result("notLanded", "The change would still add content.");
            }
            if (head != await trees.ResolveAsync(repo, copy.Source, null, ct))
                return Result("unknown", "The destination moved during proof.");
            await RecordAsync(Held, state with { Proven = commit });
            return prepared with { State = "landed", Head = head, Proof = reachable ? "ancestry" : "content" };
        }
        catch (Exception e) when (e is IOException or ArgumentException)
        {
            return Result("unknown", e.Message);
        }
    }

    Task<string> Tree(string repo, string commit, CancellationToken ct) =>
        programs.Git(repo, ct, "rev-parse", "--verify", $"{commit}^{{tree}}");

    async Task<(string Tree, string[] Conflicts)> MergeAsync(string repo, string basis, string head, string commit, CancellationToken ct)
    {
        var (code, output) = await programs.Merge(repo, ct, "merge-tree", "--write-tree", "--name-only", "--no-messages",
            "-z", $"--merge-base={basis}", head, commit);
        var fields = output.Split('\0', StringSplitOptions.RemoveEmptyEntries);
        if (fields.Length == 0 || fields[0].Length != head.Length || !fields[0].All(char.IsAsciiHexDigit) ||
            (code == 0) != (fields.Length == 1)) throw new IOException("Git returned an incomplete merge result.");
        return (fields[0], fields[1..]);
    }

    // Generated text is not merged line by line, so the line's entry stands wherever the line changed it. A path only the task
    // changed is the task's, even where Git reports a conflict on it: the line has no entry of its own to put against it.
    Task<string> EntryAsync(string repo, string revision, string path, CancellationToken ct) =>
        programs.Git(repo, ct, "--literal-pathspecs", "ls-tree", "-z", revision, "--", path);

    async Task<bool> LineChangedAsync(string repo, string basis, string head, string path, CancellationToken ct) =>
        await EntryAsync(repo, basis, path, ct) != await EntryAsync(repo, head, path, ct);

    async Task<LandResult> PrepareAsync(Occupant state, string commit, string head, MergeRules rules, CancellationToken ct)
    {
        var copy = state.Copy;
        var repo = copy.Repository;
        var basis = await programs.Git(repo, ct, "merge-base", head, commit);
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
        var changes = (await programs.Git(repo, ct, "diff", "--no-renames", "--name-only", "-z", head, tree, "--"))
            .Split('\0', StringSplitOptions.RemoveEmptyEntries).Union(conflicts).ToArray();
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
            if ((await programs.Git(copy.Path, ct, "status", "--porcelain", "-z")).Length != 0)
                return new("unknown", head, commit, tree, [], "Commit changes before preparing the task branch.");
            var prepared = await programs.Git(repo, ct, "-c", "user.name=Daoris", "-c", "user.email=daoris@daoris.invalid",
                "commit-tree", tree, "-p", commit, "-p", head, "-m", "Prepare the checked tree for landing\n\nCo-Authored-By: Daoris <daoris@daoris.invalid>");
            ct.ThrowIfCancellationRequested();
            // Pin both refs in one Git transaction. A destination rewind must
            // leave even the prepared task branch untouched. Finish checkout on stop.
            using var settle = new CancellationTokenSource(writes.Lease, writes.Clock);
            try
            {
                await programs.Feed(copy.Path, $"verify refs/heads/{copy.Source}\0{head}\0update refs/heads/{copy.Branch}\0{prepared}\0{commit}\0",
                    settle.Token, "update-ref", "--no-deref", "--stdin", "-z");
            }
            catch (IOException)
            {
                var latest = await trees.ResolveAsync(repo, copy.Source, null, ct);
                if (latest != head) return new("moved", latest, commit, "", [], "The destination moved during preparation.");
                throw;
            }
            await programs.Git(copy.Path, settle.Token, "read-tree", "-u", "-m", commit, prepared);
            commit = prepared;
        }
        return new("ready", head, commit, tree, [], Resolved: conflicts.Length > 0);
    }

    // Resolve in a private index. Never stage a conflict marker, edit the line
    // or ask Git to guess the identity of a record by its position.
    async Task<string> ResolveAsync(CopyLease copy, MergeRules rules, string[] paths, HashSet<string> tasks, List<string> unresolved,
        string basis, string head, string commit, string tree, CancellationToken ct)
    {
        var repo = copy.Repository;
        var index = $"{repo.TrimEnd('/')}/.git/worktrees/{copy.Id}/daoris-index-{Guid.NewGuid():N}";
        Task<string> Index(params string[] args) => programs.WithIndex(repo, index, ct, args);
        Task<string> Blob(string revision, string path) => programs.Git(repo, ct, "cat-file", "blob", $"{revision}:{path}");
        try
        {
            await Index("read-tree", tree);
            foreach (var path in paths)
            {
                var entry = await EntryAsync(repo, tasks.Contains(path) ? commit : head, path, ct);
                var parts = entry.Split([' ', '\t'], 4);
                if (rules.Records.TryGetValue(path, out var column))
                {
                    try
                    {
                        var rows = MergeRules.Rows(column, await Blob(basis, path), await Blob(head, path), await Blob(commit, path));
                        if (rows is null || parts[0] is not ("100644" or "100755")) { unresolved.Add(path); continue; }
                        parts[2] = await programs.Feed(repo, rows, ct, "hash-object", "-w", "--stdin");
                    }
                    catch (IOException) { unresolved.Add(path); continue; }
                }
                if (entry.Length == 0) await Index("--literal-pathspecs", "update-index", "--force-remove", "--", path);
                else await Index("update-index", "--add", "--cacheinfo", parts[0], parts[2], path);
            }
            return await Index("write-tree");
        }
        finally
        {
            Programs.Check(await programs.Hal.DeleteAsync(index, writes.Deadline));
        }
    }
}
