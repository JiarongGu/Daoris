using System.Text.Json;
using Daoris.Hal.Protocol;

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

    public static async Task<string?> DeclarationAsync(Programs programs, string repo, string head, CancellationToken ct) =>
        (await programs.Git(repo, ct, "ls-tree", "--name-only", head, "--", "daoris.json")).Length == 0
            ? null : (await programs.Git(repo, ct, "show", $"{head}:daoris.json")).TrimStart('\uFEFF');

    // Returns the exact paths carried in.
    public static async Task<string[]> PrepareAsync(Programs programs, CopyLease copy, CancellationToken ct)
    {
        var repo = copy.Repository;
        var carried = new List<string>();
        if (await DeclarationAsync(programs, repo, "HEAD", ct) is not { } text) return [];
        var settings = JsonSerializer.Deserialize<Declaration>(text, JsonSerializerOptions.Web)?.Copies;
        if (settings?.Carry is { Length: > 0 } carry)
        {
            using var source = await programs.OpenAsync(repo, ct);
            using var target = await programs.OpenAsync(copy.Path, ct, write: true);
            foreach (var path in carry)
            {
                if (string.IsNullOrEmpty(path) || path.Contains('\\') || path.Contains(':') ||
                    path.Split('/').Any(part => part is "" or "." or ".." || part.Equals(".git", StringComparison.OrdinalIgnoreCase))) continue;
                if (!await Plain(source, path) || !await Plain(target, path)) continue;
                // check-ignore omits tracked files, even if a pattern would otherwise match.
                if (!await programs.Matches(copy.Path, ct, "check-ignore", "-q", "--", path)) continue;
                if (await source.ReadAsync(path, ct) is not { } content) continue;
                if (path.LastIndexOf('/') is var slash and > 0) await target.CreateFolderAsync(path[..slash]);
                await target.WriteWholeAsync(path, content, ct);
                carried.Add(path);
            }
        }
        if (settings?.Setup is { Length: > 0 } setup) await programs.Setup(copy.Path, setup, ct);
        return [.. carried];
    }

    // The carried files and the ignored files the set-up left, each by exact path so a writer's later file beside one stays
    // at risk. A folder past BroughtListing files stays one entry; it is output, not a place a writer keeps work.
    const int BroughtListing = 5000;

    public static async Task<string[]> BroughtAsync(Programs programs, CopyLease copy, string[] carried, CancellationToken ct)
    {
        var brought = new SortedSet<string>(carried, StringComparer.Ordinal);
        using var work = await programs.OpenAsync(copy.Path, ct);
        var room = BroughtListing;
        foreach (var entry in await IgnoredAsync(programs, copy, ct))
        {
            var listed = entry.EndsWith('/') ? await FilesUnder(work, entry[..^1], room, ct) : [entry];
            if (listed is null) brought.Add(entry);
            else { room -= listed.Count; brought.UnionWith(listed); }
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
        for (var slash = path.IndexOf('/'); slash >= 0; slash = path.IndexOf('/', slash + 1))
            if (await files.StatAsync(path[..slash]) is { Link: true } or { Folder: false }) return false;
        return await files.StatAsync(path) is not ({ Link: true } or { Folder: true });
    }

    // Regenerable output costs disk, but removing it does not lose a local setting.
    static readonly HashSet<string> Output = [
        "node_modules", "bower_components", ".pnpm-store", ".yarn", "dist", "build", "out", ".next", ".nuxt", ".svelte-kit",
        ".angular", ".expo", ".output", ".vite", ".turbo", ".parcel-cache", ".cache", "target", ".gradle", ".dart_tool",
        "Pods", "vendor", "_build", ".terraform", "DerivedData", ".build", ".venv", "venv", "__pycache__", ".pytest_cache",
        ".mypy_cache", ".ruff_cache", ".tox", "coverage", ".nyc_output",
    ];

    static bool Regenerable(string path)
    {
        var parts = path.Split('/');
        return parts[..^1].Any(Output.Contains) || parts[^1] is ".DS_Store" or "Thumbs.db" or "desktop.ini" or ".eslintcache"
            || parts[^1].EndsWith(".log", StringComparison.Ordinal) || parts[^1].EndsWith(".pyc", StringComparison.Ordinal)
            || parts[^1].EndsWith(".pyo", StringComparison.Ordinal) || parts[^1].EndsWith(".tsbuildinfo", StringComparison.Ordinal);
    }

    public static async Task<string[]> IgnoredAsync(Programs programs, CopyLease copy, CancellationToken ct) =>
        (await programs.Git(copy.Path, ct, "ls-files", "-z", "--others", "--ignored", "--exclude-standard",
            "--directory", "--no-empty-directory")).Split('\0', StringSplitOptions.RemoveEmptyEntries);

    // What Copies itself carried in or the declared set-up made is not the writer's work.
    static bool IsBrought(string[] brought, string path) =>
        brought.Any(b => b == path || b.EndsWith('/') && path.StartsWith(b, StringComparison.Ordinal));

    public static async Task<string[]> AtRiskAsync(Programs programs, CopyLease copy, string[] brought, CancellationToken ct)
    {
        var paths = (await IgnoredAsync(programs, copy, ct)).Where(p => !IsBrought(brought, p)).ToArray();
        if (paths.Length == 0) return [];
        using var source = await programs.OpenAsync(copy.Repository, ct);
        using var work = await programs.OpenAsync(copy.Path, ct);
        var risks = new SortedSet<string>(StringComparer.Ordinal);
        var pending = new Stack<string>(paths);
        long remaining = 32 << 20;
        while (pending.TryPop(out var path))
        {
            ct.ThrowIfCancellationRequested();
            if (Regenerable(path)) continue;
            try
            {
                var file = await work.StatAsync(path);
                if (file is { Link: true }) continue;
                if (file is { Folder: true })
                {
                    foreach (var (child, entry) in await work.ListAsync(path))
                        if (!entry.Link && !IsBrought(brought, entry.Folder ? child + "/" : child))
                            pending.Push(entry.Folder ? child + "/" : child);
                    continue;
                }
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
            risks.Add(path);
        }
        return [.. risks];
    }
}
