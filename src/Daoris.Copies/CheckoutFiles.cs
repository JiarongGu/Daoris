using System.Text;
using System.Text.Json;
using Daoris.Hal.Protocol;
using Daoris.Repositories;

namespace Daoris.Copies;

/// <summary>All walks use Hal's entries. A link occupies no bytes of its target and is never a source of carried data.</summary>
static class CheckoutFiles
{
    public static async Task<long> BytesAsync(ILease files, CancellationToken ct)
    {
        long total = 0;
        await foreach (var (_, entry) in Walk(files, ct))
            if (!entry.Folder) total = checked(total + entry.Length);
        return total;
    }

    // Status can omit an entire repository, including one in ignored output or an ignore=all submodule.
    public static async Task CheckNestedAsync(ILease files, CancellationToken ct)
    {
        await foreach (var (path, _) in Walk(files, ct))
            if (path.EndsWith("/.git", StringComparison.OrdinalIgnoreCase))
                throw new IOException($"A save cannot keep the repository inside {path[..^5]}");
    }

    static async IAsyncEnumerable<(string, FileEntry)> Walk(ILease files,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct, string start = "")
    {
        if (await files.StatAsync(start) is not { Link: false }) yield break;
        var folders = new Stack<string>();
        folders.Push(start);
        while (folders.TryPop(out var folder))
        {
            ct.ThrowIfCancellationRequested();
            foreach (var (path, entry) in await files.ListAsync(folder))
            {
                if (entry.Link) continue;
                if (entry.Folder) folders.Push(path);
                yield return (path, entry);
            }
        }
    }

    sealed record Declaration(Settings? Copies);
    sealed record Settings(string[]? Carry, string[]? Setup);

    public static async Task<string?> DeclarationAsync(RepositoryCalls repositories, string repo, string head, CancellationToken ct) =>
        await repositories.AskAsync(repo, r => r.EntryAsync(head, "daoris.json", ct), ct) is not { } entry ? null
            : Encoding.UTF8.GetString(await repositories.AskAsync(repo, r => r.BlobAsync(entry.Id, 4 << 20, ct), ct)
                ?? throw new IOException("daoris.json is over 4 MiB.")).TrimStart('\uFEFF');

    // Returns the exact paths carried in. The part of the token that is a limit of time comes beside it.
    public static async Task<string[]> PrepareAsync(Folders folders, GitPrograms git, RepositoryCalls repositories, CopyLease copy, string? there,
        CancellationToken ct, CancellationToken expired)
    {
        var repo = copy.Repository;
        var carried = new List<string>();
        if (await DeclarationAsync(repositories, repo, "HEAD", ct) is not { } text) return [];
        var settings = JsonSerializer.Deserialize<Declaration>(text, JsonSerializerOptions.Web)?.Copies;
        if (settings?.Carry is { Length: > 0 } carry)
        {
            using var source = await folders.OpenAsync(repo, ct);
            using var target = await folders.OpenAsync(copy.Path, ct, write: true);
            List<string> candidates = [];
            foreach (var path in carry.Distinct(StringComparer.Ordinal))
            {
                if (string.IsNullOrEmpty(path) || !CopyFiles.Relative(folders.Portable, path)) continue;
                if (await Plain(source, path) && await Plain(target, path)) candidates.Add(path);
            }
            foreach (var path in await new Checkout(git, copy.Path).IgnoredAsync(candidates, ct))
            {
                if (await source.ReadAsync(path, ct) is not { } content) continue;
                if (path.LastIndexOf('/') is var slash and > 0) await target.CreateFolderAsync(path[..slash]);
                await target.WriteWholeAsync(path, content, ct);
                carried.Add(path);
            }
        }
        // The share transfers the contents alone. Restore execute access before setup, in one managed call
        // for all the carried files. The names are positional arguments, including any quotes and spaces.
        if (there is not null && carried.Count > 0)
            await git.DeclaredAsync(copy.Path, ["/bin/sh", "-ec", """
                from=$1
                shift
                n=$#
                for file do
                    if [ -x "$from/$file" ]; then set -- "$@" "./$file"; fi
                done
                shift "$n"
                if [ "$#" -gt 0 ]; then exec chmod u+x -- "$@"; fi
                """.ReplaceLineEndings("\n"), "carry", there, .. carried], ct);
        if (settings?.Setup is { Length: > 0 } setup)
        {
            try { await git.DeclaredAsync(copy.Path, setup, ct, expired); }
            catch (DeclaredFailure error) { throw new CopyRefusedException(error.Message) { Code = CopyRefusedException.Setup }; }
        }
        return [.. carried];
    }

    // The carried files and the ignored files the set-up left, each by exact path so a writer's later file beside one stays
    // at risk. A folder past BroughtListing files stays one entry; it is output, not a place a writer keeps work.
    const int BroughtListing = 5000;

    public static async Task<string[]> BroughtAsync(Folders folders, GitPrograms git, CopyLease copy, string[] carried, CancellationToken ct)
    {
        var brought = new SortedSet<string>(carried, StringComparer.Ordinal);
        using var work = await folders.OpenAsync(copy.Path, ct);
        foreach (var entry in (await new Checkout(git, copy.Path).StatusAsync(Untracked.Files, ct, ignored: true)).Where(file => file.Ignored).Select(file => file.Path))
        {
            var listed = entry.EndsWith('/') ? await FilesUnder(work, entry[..^1], BroughtListing, ct) : [entry];
            if (listed is null) brought.Add(entry);
            else brought.UnionWith(listed);
        }
        return [.. brought];
    }

    static async Task<List<string>?> FilesUnder(ILease files, string folder, int room, CancellationToken ct)
    {
        var listed = new List<string>();
        await foreach (var (path, entry) in Walk(files, ct, folder))
        {
            if (entry.Folder) continue;
            if (listed.Count >= room) return null;
            listed.Add(path);
        }
        return listed;
    }

    static async Task<bool> Plain(ILease files, string path)
    {
        try
        {
            for (var slash = path.IndexOf('/'); slash >= 0; slash = path.IndexOf('/', slash + 1))
                if (await files.StatAsync(path[..slash]) is { Link: true } or { Folder: false }) return false;
            return await files.StatAsync(path) is not ({ Link: true } or { Folder: true });
        }
        catch (HalFault e) when (e.Fault == Fault.BadName) { return false; }   // this system has no such name
    }

    // Regenerable output costs disk, but removing it does not lose a local setting.
    static readonly HashSet<string> Output = [
        "node_modules", "bower_components", ".pnpm-store", ".yarn", "dist", "build", "out", ".next", ".nuxt", ".svelte-kit",
        ".angular", ".expo", ".output", ".vite", ".turbo", ".parcel-cache", ".cache", "target", ".gradle", ".dart_tool",
        "Pods", "vendor", "_build", ".terraform", "DerivedData", ".build", ".venv", "venv", "__pycache__", ".pytest_cache",
        ".mypy_cache", ".ruff_cache", ".tox", "coverage", ".nyc_output",
        // Copies of files Daoris keeps, put here for the agent to read (note 103).
        ".daoris",
    ];

    static bool Regenerable(string path)
    {
        var parts = path.Split('/');
        return parts[..^1].Any(Output.Contains) || parts[^1] is ".DS_Store" or "Thumbs.db" or "desktop.ini" or ".eslintcache"
            || parts[^1].EndsWith(".log", StringComparison.Ordinal) || parts[^1].EndsWith(".pyc", StringComparison.Ordinal)
            || parts[^1].EndsWith(".pyo", StringComparison.Ordinal) || parts[^1].EndsWith(".tsbuildinfo", StringComparison.Ordinal);
    }

    // What Copies itself carried in or the declared set-up made is not the writer's work.
    static bool IsBrought(string[] brought, string path) =>
        brought.Any(b => b == path || b.EndsWith('/') && path.StartsWith(b, StringComparison.Ordinal));

    /// <summary><paramref name="at"/>: where the checkout is now, which is beside its own path once it is moved aside.</summary>
    public static async Task<string[]> AtRiskAsync(Folders folders, Checkout files, CopyLease copy, string at, string[] ignored, string[] brought, CancellationToken ct)
    {
        var paths = ignored.Where(p => !IsBrought(brought, p)).ToArray();
        if (paths.Length == 0) return [];
        using var source = await folders.OpenAsync(copy.Repository, ct);
        using var work = await folders.OpenAsync(at, ct);
        var risks = new SortedDictionary<string, DateTimeOffset>(StringComparer.Ordinal);
        // One the set-up brought may list what a later build wrote.
        var builds = new SortedSet<string>(StringComparer.Ordinal);
        var pending = new Stack<string>(paths);
        long remaining = 32 << 20;
        while (pending.TryPop(out var path))
        {
            ct.ThrowIfCancellationRequested();
            if (Regenerable(path)) continue;
            var modified = DateTimeOffset.MaxValue;
            try
            {
                var file = await work.StatAsync(path);
                if (file is { Link: true }) continue;
                if (file is { Folder: true })
                {
                    foreach (var (child, entry) in await work.ListAsync(path))
                    {
                        if (!entry.Folder && !entry.Link && DotnetOutput.IsRecord(child)) builds.Add(child);
                        if (!entry.Link && !IsBrought(brought, entry.Folder ? child + "/" : child))
                            pending.Push(entry.Folder ? child + "/" : child);
                    }
                    continue;
                }
                modified = file?.Modified ?? modified;
                if (file is { Length: <= 4 << 20 } && await Plain(source, path) &&
                    await source.StatAsync(path) is { } original && file.Length == original.Length &&
                    2 * file.Length <= remaining)
                {
                    remaining -= 2 * file.Length;
                    if (await source.ReadAsync(path, ct) is { } before && await work.ReadAsync(path, ct) is { } after &&
                        before.AsSpan().SequenceEqual(after)) continue;
                }
            }
            catch (HalFault) { } // A comparison that failed cannot certify a surviving copy.
            risks[path] = modified;
        }
        if (builds.Count > 0) await DotnetOutput.ExceptAsync(work, copy.Path, folders.Portable, builds, risks, await files.KeptAsync(ct), ct);
        return [.. risks.Keys];
    }
}
