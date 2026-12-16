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
            if (tip != commit) return Result("unknown", "The task branch moved.");
            if (message.Kind == Prepare)
            {
                if (head != ask.Head) return Result("moved", "The destination moved.");
                if (ask.Rules is not { } rules || rules.Invalid() is not null)
                    return Result("unknown", "Invalid merge rules.");
                var plan = await PrepareAsync(copy, state.Identity!, commit, head, rules, ct);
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
            // Reconstruct the change against the *old* line even after a fast-forward.
            // A normal merge base would now be the candidate itself.
            if (state.Prepared is not { } prepared || prepared.Commit != commit || prepared.Head != ask.Head)
                return Result("unknown", "No matching prepared landing.");
            if (prepared.Tree == await Tree(repo, ask.Head, ct)) return Result("notLanded", "The candidate is empty.");
            var (tree, conflicts) = await MergeAsync(repo, ask.Head, head, commit, ct);
            if (conflicts.Length > 0) return Result("unknown", "Conflicts comparing the landing.", conflicts);
            if (tree != await Tree(repo, head, ct)) return Result("notLanded", "The change would still add content.");
            if (head != await trees.ResolveAsync(repo, copy.Source, null, ct))
                return Result("unknown", "The destination moved during proof.");
            await RecordAsync(Held, state with { Proven = commit });
            return prepared with { State = "landed", Head = head };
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

    async Task<LandResult> PrepareAsync(CopyLease copy, string identity, string commit, string head, MergeRules rules, CancellationToken ct)
    {
        var repo = copy.Repository;
        var basis = await programs.Git(repo, ct, "merge-base", head, commit);
        var changes = (await programs.Git(repo, ct, "diff", "--no-renames", "--name-only", "-z", basis, commit, "--"))
            .Split('\0', StringSplitOptions.RemoveEmptyEntries);
        var config = changes.Where(p => p.Equals("daoris.json", StringComparison.OrdinalIgnoreCase) ||
            p.Equals("daoris.lock", StringComparison.OrdinalIgnoreCase)).ToArray();
        if (config.Length > 0) return new("person", head, commit, "", config, "Configuration needs the person.");
        if (changes.All(rules.IsGenerated)) return new("notLanded", head, commit, "", [], "The candidate is empty.");
        var (tree, conflicts) = await MergeAsync(repo, basis, head, commit, ct);
        var overrides = changes.Union(conflicts).Where(p => rules.IsGenerated(p) || rules.Records.ContainsKey(p)).ToArray();
        var unresolved = conflicts.Except(overrides).ToList();
        if (overrides.Length > 0 && unresolved.Count == 0)
            tree = await ResolveAsync(copy, rules, overrides, unresolved, basis, head, commit, tree, ct);
        if (unresolved.Count > 0) return new("unknown", head, commit, "", [.. unresolved], "Merge conflict.");
        var original = await Tree(repo, commit, ct);
        if (tree == await Tree(repo, head, ct))
            return new("landed", head, commit, original, [], "The nonempty change is already on the line.");
        if (basis != head || tree != original)
        {
            // Advance only the task, keeping both parents and a clean builder checkout.
            // Checks and the repository command must see this same named commit.
            await trees.CheckAsync(copy with { Commit = commit }, identity, ct);
            if ((await programs.Git(copy.Path, ct, "status", "--porcelain", "-z")).Length != 0)
                return new("unknown", head, commit, tree, [], "Commit changes before preparing the task branch.");
            commit = await programs.Git(repo, ct, "-c", "user.name=Daoris", "-c", "user.email=daoris@daoris.invalid",
                "commit-tree", tree, "-p", commit, "-p", head, "-m", "Prepare the checked tree for landing\n\nCo-Authored-By: Daoris <daoris@daoris.invalid>");
            await programs.Git(copy.Path, ct, "merge", "--ff-only", "--quiet", commit);
        }
        return new("ready", head, commit, tree, [], Resolved: conflicts.Length > 0);
    }

    // Resolve in a private index. Never stage a conflict marker, edit the line
    // or ask Git to guess the identity of a record by its position.
    async Task<string> ResolveAsync(CopyLease copy, MergeRules rules, string[] paths, List<string> unresolved,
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
                var entry = await programs.Git(repo, ct, "--literal-pathspecs", "ls-tree", "-z", head, "--", path);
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
