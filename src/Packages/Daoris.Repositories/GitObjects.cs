using System.Text;
using Daoris.Hal.Protocol;

namespace Daoris.Repositories;

/// <summary>A repository lease's questions answered by Git itself, one program for most of them.</summary>
sealed class GitObjects(GitPrograms git, string folder, string? registration) : IRepositoryLease
{
    public void Dispose() { }

    const string Heads = "refs/heads/";

    // One Git says both, so they are of one moment. Before the first commit it says neither, and only the second can tell which branch that is.
    public async ValueTask<(string? Branch, string? Commit)> HeadAsync(CancellationToken ct)
    {
        static string Short(string reference) => reference.StartsWith(Heads, StringComparison.Ordinal) ? reference[Heads.Length..] : reference;
        var said = await git.TextAsync(folder, ct, "rev-parse", "--revs-only", "HEAD", "--symbolic-full-name", "HEAD");
        if (said.Split('\n', StringSplitOptions.TrimEntries) is [{ Length: > 0 } commit, var name]) return (name == "HEAD" ? null : Short(name), commit);
        var (_, branch) = await git.AnswerAsync(folder, ct, "symbolic-ref", "--quiet", "HEAD");
        return (branch.Length == 0 ? null : Short(branch), null);
    }

    public async ValueTask<string> CommitAsync(string reference, CancellationToken ct)
    {
        if (reference == "HEAD") return await git.TextAsync(folder, ct, "rev-parse", "--verify", "HEAD");
        // Git lets a branch hold nothing but a commit, and this takes a name for a name alone, never for a revision.
        if (reference.StartsWith(Heads, StringComparison.Ordinal)) return await git.TextAsync(folder, ct, "show-ref", "--verify", "--hash", reference);
        await git.TextAsync(folder, ct, "check-ref-format", reference);
        return await git.TextAsync(folder, ct, "rev-parse", "--verify", "--end-of-options", $"{reference}^{{commit}}");
    }

    public async ValueTask<IReadOnlyList<string>> ReferencesAsync(string under, CancellationToken ct) =>
        (await git.TextAsync(folder, ct, "for-each-ref", "--format=%(refname)", under)).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public async ValueTask<string> TreeAsync(string revision, CancellationToken ct) =>
        await git.TextAsync(folder, ct, "rev-parse", "--verify", $"{revision}^{{tree}}");

    public async ValueTask<IReadOnlyList<string>> LocalKeysAsync(CancellationToken ct)
    {
        var keys = await git.TextAsync(folder, ct, "config", "--show-scope", "--name-only", "--list");
        return [.. keys.Split('\n').Select(line => line.Split('\t', 2))
            .Where(parts => parts is ["local" or "worktree", _]).Select(parts => parts[1])];
    }

    public async ValueTask<bool> IsAncestorAsync(string earlier, string later, CancellationToken ct) =>
        await git.MatchesAsync(folder, ct, "merge-base", "--is-ancestor", earlier, later);

    public async ValueTask<string?> MergeBaseAsync(string one, string other, CancellationToken ct) =>
        await git.AnswerAsync(folder, ct, "merge-base", one, other) is (0, { Length: > 0 } found) ? found : null;

    // "mode type id", a tab and the path, which may hold a tab of its own.
    static (string Path, string Mode, string Id) Listed(string line)
    {
        var tab = line.IndexOf('\t');
        return tab >= 0 && line[..tab].Split(' ') is [var mode, _, { Length: 40 or 64 } id] && id.All(char.IsAsciiHexDigit)
            ? (line[(tab + 1)..], mode, id) : throw new InvalidDataException("Invalid Git tree entry.");
    }

    public async ValueTask<(string Path, string Mode, string Id)?> EntryAsync(string revision, string path, CancellationToken ct) =>
        await git.TextAsync(folder, ct, "--literal-pathspecs", "ls-tree", "-z", revision, "--", path) is { Length: > 0 } line ? Listed(line.TrimEnd('\0')) : null;

    public async ValueTask<IReadOnlyList<(string Path, string Mode, string Id)>?> FilesAsync(string revision, int most, CancellationToken ct)
    {
        var files = new List<(string, string, string)>();
        var more = false;
        await git.EntriesAsync(folder, line =>
        {
            if (files.Count < most) files.Add(Listed(line));
            else more = true;
        }, ct, "ls-tree", "-r", "-z", "--full-tree", revision);
        return more ? null : files;
    }

    public async ValueTask<byte[]?> BlobAsync(string id, int most, CancellationToken ct)
    {
        try { return await git.BytesAsync(folder, most, ct, "cat-file", "blob", id); }
        catch (InvalidDataException) { return null; }
    }

    /// <summary>Many blobs from a few programs, however many they are: one says how long each is, and one more gives each load of them. A lone one is given at
    /// once, and cut off where it is too long.</summary>
    internal async Task BlobsAsync(IReadOnlyList<string> ids, int most, Action<string, byte[]?, string?> each, CancellationToken ct)
    {
        const int line = 128, load = 8 << 20;
        var (fit, bytes, told) = (new List<string>(), 0L, 0);
        if (ids is [var only])
        {
            byte[] said;
            try { said = await AskAsync(ids, most + line, "--batch"); }
            catch (InvalidDataException) { each(only, null, null); return; }
            Take(said);
        }
        else if (ids.Count > 0)
        {
            var sizes = Encoding.ASCII.GetString(await AskAsync(ids, checked(ids.Count * line), "--batch-check"));
            foreach (var said in sizes.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                if (Length(said, out var id) is not { } length) Tell(id, null, said);
                else if (length > most) Tell(id, null, null);
                else
                {
                    if (fit.Count > 0 && bytes + length > load) await LoadAsync();
                    fit.Add(id);
                    bytes += length + line;
                }
            }
            if (fit.Count > 0) await LoadAsync();
        }
        if (told != ids.Count) throw new InvalidDataException("Git did not answer for every file.");

        Task<byte[]> AskAsync(IEnumerable<string> names, int limit, string how) =>
            git.BytesAsync(folder, string.Concat(names.Select(id => id + "\n")), limit, ct, "cat-file", "--buffer", how);

        async Task LoadAsync()
        {
            var said = await AskAsync(fit, checked((int)bytes), "--batch");
            fit.Clear();
            bytes = 0;
            Take(said);
        }

        // "id blob length" and the content, each on lines of its own, or "id missing" alone.
        void Take(byte[] said)
        {
            for (var at = 0; at < said.Length;)
            {
                var end = Array.IndexOf(said, (byte)'\n', at);
                if (end < 0) throw new InvalidDataException("Git's answer was cut short.");
                var head = Encoding.ASCII.GetString(said, at, end - at);
                at = end + 1;
                if (Length(head, out var id) is not { } length) Tell(id, null, head);
                else
                {
                    // The limit on the whole answer has room for the first line, and a file can be too long by less than that.
                    Tell(id, length > most ? null : said[at..(at + (int)length)], null);
                    at += (int)length + 1;
                }
            }
        }

        static long? Length(string head, out string id)
        {
            var parts = head.Split(' ');
            id = parts[0];
            return parts is [_, "blob", var size] && long.TryParse(size, out var length) ? length : null;
        }

        void Tell(string id, byte[]? content, string? why)
        {
            told++;
            each(id, content, why is null ? null : $"Git gives no file for {why}.");
        }
    }

    public async ValueTask<IReadOnlyList<(string Path, int? Added, int? Removed)>> ChangesAsync(string from, string to, bool counted, CancellationToken ct)
    {
        var changes = new List<(string, int?, int?)>();
        await git.ShowAsync(folder, line => changes.Add(counted ? Checkout.Counted(line) : (line, null, null)), null, ct,
            ["diff", .. Checkout.Plain, counted ? "--numstat" : "--name-only", "-z", from, to, "--"]);
        return changes;
    }

    public async ValueTask<byte[]> PatchAsync(string from, string to, string path, CancellationToken ct)
    {
        using var patch = new MemoryStream();
        await git.ShowAsync(folder, null, bytes => patch.Write(bytes.Span), ct, ["diff", .. Checkout.Plain, from, to, "--", path]);
        return patch.ToArray();
    }

    public async ValueTask<string> AddBlobAsync(ReadOnlyMemory<byte> content, CancellationToken ct) =>
        await git.FeedAsync(folder, content, ct, "hash-object", "-w", "--stdin");

    public async ValueTask<string> AddTreeAsync(string? basis, IReadOnlyList<(string Path, string? Mode, string? Id)> entries, CancellationToken ct) =>
        await PrivateIndex.UseAsync(git, folder, registration!, async index =>
        {
            await index(["read-tree", basis ?? "--empty"]);
            foreach (var (path, mode, id) in entries)
                await index(mode is null || id is null ? ["--literal-pathspecs", "update-index", "--force-remove", "--", path]
                    : ["update-index", "--add", "--cacheinfo", mode, id, path]);
            return await index(["write-tree"]);
        }, ct);

    // Git takes the time from its own clock.
    public async ValueTask<string> AddCommitAsync(string tree, IReadOnlyList<string> parents, string message,
        (string Name, string Email, DateTimeOffset At) by, CancellationToken ct) =>
        await git.TextAsync(folder, ct, ["-c", $"user.name={by.Name}", "-c", $"user.email={by.Email}", "commit-tree", tree,
            .. parents.SelectMany(parent => new[] { "-p", parent }), "-m", message]);
}
