using System.Text;
using System.Text.Json;
using Daoris.Hal.Protocol;

namespace Daoris.Copies;

/// <summary>Which ignored files a .NET build here says it wrote, and can write again from a project the save keeps. The evidence is MSBuild's own list
/// of a project's outputs, the one `dotnet clean` deletes by, and NuGet's account of its restore. A folder's name, or a project beside it, is none:
/// what neither names stays the writer's.</summary>
static class DotnetOutput
{
    const string Listing = ".FileListAbsolute.txt", Restore = "project.assets.json";

    public static bool IsRecord(string path) => path.EndsWith("proj" + Listing, StringComparison.Ordinal) || path.EndsWith("/" + Restore, StringComparison.Ordinal);

    /// <summary>Takes from <paramref name="risks"/> what these records account for. They name files by where the checkout was built,
    /// <paramref name="home"/>, also once it is moved aside. <paramref name="kept"/>: every file the save keeps.</summary>
    public static async Task ExceptAsync(ILease work, string home, Func<string, string> portable, IEnumerable<string> records,
        SortedDictionary<string, DateTimeOffset> risks, IReadOnlyCollection<string> kept, CancellationToken ct)
    {
        var root = home.TrimEnd('/') + "/";
        var projects = kept.Where(path => path.EndsWith("proj", StringComparison.Ordinal)).ToHashSet(StringComparer.Ordinal);
        var named = kept.ToLookup(Name, StringComparer.Ordinal);
        long remaining = 32 << 20;
        var outputs = new Dictionary<string, DateTimeOffset>(StringComparer.Ordinal);
        var compiled = new List<(string Name, string Path)>();
        foreach (var record in records)
        {
            ct.ThrowIfCancellationRequested();
            // What cannot be read or understood accounts for nothing.
            try { await (record.EndsWith(Listing, StringComparison.Ordinal) ? BuiltAsync(record) : RestoredAsync(record)); }
            catch (Exception e) when (e is HalFault or JsonException or InvalidOperationException) { }
        }
        // Git made this file with the checkout, so nothing older was written here. A package's files keep the time they were packed.
        var born = (await work.StatAsync(".git"))?.Modified ?? default;
        var intermediates = compiled.ToLookup(c => c.Name, c => c.Path, StringComparer.Ordinal);
        foreach (var (path, modified) in risks.ToArray())
        {
            if (!outputs.TryGetValue(path, out var listed)) continue;
            ct.ThrowIfCancellationRequested();
            try
            {
                // An incremental compile can replace a binary without rewriting the list. Compare its
                // contents with the compiler's copy. A later compile alone says nothing about this file.
                if (Generated(path) ? modified <= listed || await CopiedAsync(path, intermediates[Name(path)], independent: true)
                    : modified < born || await CopiedAsync(path, named[Name(path)])) risks.Remove(path);
            }
            catch (HalFault) { }
        }

        static string Name(string path) => path[(path.LastIndexOf('/') + 1)..];

        string? Here(string? path) => path is not null && portable(path) is var text && text.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? text[root.Length..] : null;

        async Task<byte[]?> Read(string path)
        {
            if (await work.StatAsync(path) is not { Folder: false, Link: false } file || file.Length > remaining) return null;
            remaining -= file.Length;
            return await work.ReadAsync(path, ct);
        }

        async Task<bool> Survives(string project) => projects.Contains(project) && await work.StatAsync(project) is { Folder: false, Link: false };

        async Task RestoredAsync(string record)
        {
            var folder = record[..^Restore.Length];
            if (await Read(record) is not { } bytes) return;
            using var json = JsonDocument.Parse(bytes);
            if (!json.RootElement.TryGetProperty("project", out var made) || !made.TryGetProperty("restore", out var restore) ||
                !restore.TryGetProperty("projectPath", out var from) || !restore.TryGetProperty("outputPath", out var to) ||
                Here(to.GetString())?.TrimEnd('/') + "/" != folder || Here(from.GetString()) is not { } project || !await Survives(project)) return;
            var name = folder + Name(project);
            foreach (var path in new[] { record, folder + "project.nuget.cache", name + ".nuget.dgspec.json", name + ".nuget.g.props", name + ".nuget.g.targets" })
                risks.Remove(path);
        }

        async Task BuiltAsync(string record)
        {
            var folder = record[..(record.LastIndexOf('/') + 1)];
            var file = record[folder.Length..^Listing.Length];
            if (!await ProjectAsync(folder, file) || await Read(record) is not { } bytes) return;
            var name = file[..file.LastIndexOf('.')];
            var listed = Encoding.UTF8.GetString(bytes).Split('\n').Select(line => Here(line.Trim())).OfType<string>().ToHashSet(StringComparer.Ordinal);
            if (await work.StatAsync(record) is not { Folder: false, Link: false } manifest) return;
            foreach (var path in listed)
                if (!outputs.TryGetValue(path, out var first) || manifest.Modified < first) outputs[path] = manifest.Modified;
            // The compiler's working files, with those it leaves off its list.
            bool Working(string path) => path.StartsWith(folder, StringComparison.Ordinal) && (listed.Contains(path) || path == record || path[folder.Length..] is var own &&
                (own == name + ".assets.cache" || own == name + ".GlobalUsings.g.cs" || own is "apphost.exe" or "apphost"
                    || own.StartsWith(".NET", StringComparison.Ordinal) && own.EndsWith(".AssemblyAttributes.cs", StringComparison.Ordinal) && !own.Contains('/')));
            foreach (var (path, entry) in await work.ListAsync(folder.TrimEnd('/')))
                if (!entry.Folder && !entry.Link && Working(path) && Generated(path))
                    compiled.Add((Name(path) == "apphost.exe" ? name + ".exe" : Name(path), path));
            foreach (var path in risks.Keys.Where(Working).ToArray()) risks.Remove(path);
        }

        // The project a list is named for, in the nearest folder above it.
        async Task<bool> ProjectAsync(string folder, string file)
        {
            for (var place = folder; place.Length > 0;)
            {
                place = place[..(place.TrimEnd('/').LastIndexOf('/') + 1)];
                if (await Survives(place + file)) return true;
            }
            return false;
        }

        async Task<bool> CopiedAsync(string path, IEnumerable<string> sources, bool independent = false)
        {
            if (await work.StatAsync(path) is not { Folder: false, Link: false } file) return false;
            foreach (var source in sources)
                // A hard link to an ignored intermediate changes with the output. A source in the save survives either way.
                if (await work.StatAsync(source) is { Folder: false, Link: false } there && there.Length == file.Length &&
                    (!independent || file.Identity is not null && there.Identity is not null && file.Identity != there.Identity) &&
                    await Read(source) is { } before && await Read(path) is { } after && before.AsSpan().SequenceEqual(after)) return true;
            return false;
        }
    }

    // Files a build makes rather than copies.
    static bool Generated(string path) =>
        new[] { ".dll", ".exe", ".pdb", ".deps.json", ".runtimeconfig.json" }.Any(end => path.EndsWith(end, StringComparison.Ordinal))
        || path.Contains("/.msCoverageSourceRootsMapping_", StringComparison.Ordinal);
}
