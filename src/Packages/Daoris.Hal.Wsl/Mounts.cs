using System.Text.RegularExpressions;

namespace Daoris.Hal.Wsl;

/// <summary>What a distribution has mounted, from its own `/proc/self/mountinfo`: which of it is a folder of Windows, by the name Windows has for it.
/// The kernel's table is read as text and no mount is touched, so a share that no longer answers holds nothing up. That table, its escapes and the
/// mark of a drive (`aname=drvfs`) are where Orca reads them too (wsl-guest-drive-mountinfo.ts, MIT, see THIRD-PARTY-NOTICES.md). Daoris also names
/// shares and parts of a drive, and leaves out a mount that another covers.</summary>
sealed partial class Mounts
{
    const string Characters = "\"*:<>?\\|";   // with the controls, what a name there can hold and one of Windows cannot

    /// <summary>One mount: where it is, without the last separator, and the folder of Windows it shows, if it is one that has a name.</summary>
    sealed record Mount(string Id, string Parent, string Point, bool Windows, string? Here);

    readonly List<Mount> all = [];
    readonly ILookup<string, Mount> inside;
    readonly Mount? top;

    /// <param name="lines">The lines of `mountinfo`.</param>
    /// <param name="told">What `wslpath` calls a mount whose own line names no folder, behind that line's spelling of its place.</param>
    public Mounts(IEnumerable<string> lines, IEnumerable<string> told)
    {
        var names = told.Select(line => line.Split(' ', 2)).Where(parts => parts.Length == 2).DistinctBy(parts => parts[0]).ToDictionary(parts => parts[0], parts => parts[1]);
        foreach (var line in lines)
        {
            // id parent device root point options [optional ...] - type source options
            var fields = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var dash = Array.IndexOf(fields, "-", Math.Min(6, fields.Length));   // a place can be named so too
            if (dash < 0 || fields.Length < dash + 3) continue;
            var (type, source, options) = (fields[dash + 1], Plain(fields[dash + 2]), Plain(string.Join(' ', fields[(dash + 3)..])));
            var shown = type switch
            {
                "drvfs" => Place(source),
                "9p" => Place(source) ?? Place(Drive().Match(options).Groups["path"].Value),
                "virtiofs" => names.TryGetValue(fields[4], out var name) ? Place(name) : null,
                _ => null,
            };
            var windows = type == "drvfs" || type == "9p" && Drive().IsMatch(options) || type == "virtiofs" && shown is not null;
            all.Add(new(fields[0], fields[1], Plain(fields[4]).TrimEnd('/'), windows, windows && shown is not null ? shown + Spelled(Plain(fields[3]).TrimEnd('/')) : null));
        }
        inside = all.Where(mount => mount.Id != mount.Parent).ToLookup(mount => mount.Parent);
        top = all.FirstOrDefault(mount => mount.Point.Length == 0 && (mount.Id == mount.Parent || all.All(other => other.Id != mount.Parent)));
    }

    /// <summary>The folders of Windows that are reached there, as they were mounted.</summary>
    public IEnumerable<SiteRoot> Roots => all.Where(mount => mount.Here is not null && ReferenceEquals(Holding(mount.Point), mount)).Select(mount => new SiteRoot(mount.Here!, mount.Point));

    /// <summary>Whether a folder there is one of Windows.</summary>
    public bool IsWindows(string folder) => Holding(folder.TrimEnd('/')) is { Windows: true };

    // As the kernel walks a path: into the first mount on the way, and from that one on. What another mount covers is never come to.
    Mount? Holding(string path)
    {
        var at = top;
        for (var left = all.Count; at is not null && left > 0; left--)
        {
            if (inside[at.Id].Where(mount => Rest(path, mount.Point, StringComparison.Ordinal) is not null).MinBy(mount => mount.Point.Length) is not { } next) break;
            at = next;
        }
        return at;
    }

    /// <summary>What follows a folder in a path that it holds, with the separator before it. Empty for the folder itself, none for any other path.</summary>
    public static string? Rest(string path, string folder, StringComparison names) =>
        path.StartsWith(folder, names) && (path.Length == folder.Length || path[folder.Length] == '/') ? path[folder.Length..] : null;

    /// <summary>The name a folder has in Linux, from the one Windows gives it. Windows spells a character its names cannot hold by one of its private
    /// ones, as it does on any disk that Linux wrote.</summary>
    public static string Linux(string windows) => string.Concat(windows.Select(c => c > '\uF000' && Foreign((char)(c - '\uF000')) ? (char)(c - '\uF000') : c));

    /// <summary>The name Windows gives a folder that has this one in Linux.</summary>
    public static string Spelled(string linux) => string.Concat(linux.Select(c => Foreign(c) ? (char)(c + '\uF000') : c));

    static bool Foreign(char c) => c is > '\0' and < ' ' || Characters.Contains(c);

    // `C:\`, `C:`, `\\server\share`, or the last with `UNC` for its first separator. Only a drive or a share is a name both sides can keep.
    static string? Place(string text)
    {
        var name = text.Replace('\\', '/').TrimEnd('/');
        if (name.StartsWith("UNC/", StringComparison.OrdinalIgnoreCase)) name = "//" + name[4..];
        if (name.Length < 2 || name[0] == '/' && name[1] != '/' || Own().IsMatch(name)) return null;
        try { return FilePath.Parse(name.Length == 2 ? name + "/" : name).Text.TrimEnd('/'); }
        catch (ArgumentException) { return null; }
    }

    static string Plain(string field) => Escape().Replace(field, code => ((char)Convert.ToInt32(code.Groups[1].Value, 8)).ToString());

    [GeneratedRegex(@"\\([0-7]{3})")] private static partial Regex Escape();
    // `/usr/lib/wsl/drivers` and other folders of WSL's own come by 9p as well, under other names.
    [GeneratedRegex(@"(?:^|,)aname=drvfs(?=[;,]|$)(?:;path=(?<path>[^;]*);)?")] private static partial Regex Drive();
    [GeneratedRegex(@"^//(?:wsl\.localhost|wsl\$)(?:/|$)", RegexOptions.IgnoreCase)] private static partial Regex Own();
}
