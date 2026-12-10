namespace Daoris.Hal.Windows;

/// <summary>Windows' spelling of a path. A plain path is read as Windows reads it (either separator, `.` and `..` resolved,
/// a name's trailing dots and spaces trimmed, by .NET's own `Path.GetFullPath`); a verbatim one (`\\?\`, `\\?\UNC\`) is
/// read as written. A path on whatever drive is current, a climb above its root and a NUL are refused. Written for a
/// program, a path under the root `/` (no place on Windows), a name holding `:` (a stream of another file) or `\` (two
/// names), and a name ending in a dot or a space (which a program would read without it) are refused; the files take the
/// verbatim spelling, which keeps such a name.</summary>
public sealed class WindowsPaths : IPaths
{
    public FilePath FromSystem(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Contains('\0')) return FilePath.Parse(text);   // refused there: a NUL ends the string Windows reads
        var s = text.Replace('\\', '/');
        var verbatim = s.StartsWith("//?/", StringComparison.Ordinal);
        if (s.StartsWith("//?/UNC/", StringComparison.OrdinalIgnoreCase)) s = "//" + s[8..];
        else if (verbatim) s = s[4..];
        var rootEnd = RootEnd(s);
        if (rootEnd == 0) throw new ArgumentException($"'{text}' names no absolute place: it is on whatever drive is current", nameof(text));
        if (rootEnd < 0) return FilePath.Parse(s);   // refused there
        var names = new List<string>();
        foreach (var name in s[rootEnd..].Split('/'))
        {
            if (name is "" or ".") continue;
            if (name != "..") names.Add(name);
            else if (names.Count == 0) throw new ArgumentException($"'{text}' names no absolute place: it climbs above its root", nameof(text));
            else names.RemoveAt(names.Count - 1);
        }
        var resolved = s[..rootEnd] + "/" + string.Join('/', names);
        return FilePath.Parse(verbatim ? resolved : Path.GetFullPath(resolved.Replace('/', '\\')).Replace('\\', '/'));
    }

    public string ToSystem(FilePath path) => Readable(path);

    /// <summary>Where the root of a '/'-spelled absolute path ends (a drive, a share with its name); 0 for the root `/`, -1
    /// for none.</summary>
    static int RootEnd(string s)
    {
        if (s.Length >= 3 && char.IsAsciiLetter(s[0]) && s[1] == ':' && s[2] == '/') return 2;
        if (!s.StartsWith("//", StringComparison.Ordinal)) return s.StartsWith('/') ? 0 : -1;
        var server = s.IndexOf('/', 2);
        if (server < 3 || server + 1 >= s.Length || s[server + 1] == '/') return -1;
        var share = s.IndexOf('/', server + 1);
        return share < 0 ? s.Length : share;
    }

    /// <summary>The plain spelling a program reads as this very place: refused for a name ending in a dot or a space.</summary>
    internal static string Readable(FilePath path)
    {
        for (FilePath? at = path; at is { IsRoot: false } place; at = place.Parent)
            if (place.Name.EndsWith('.') || place.Name.EndsWith(' '))
                throw new ArgumentException($"'{path}' holds a name ending in a dot or a space, which a program of Windows reads without it", nameof(path));
        return Plain(path);
    }

    /// <summary>The verbatim spelling (`\\?\`), for files: what the path value says is what the system reads, no trailing dot
    /// or space trimmed, no length limit.</summary>
    internal static string Verbatim(FilePath path)
    {
        var plain = Plain(path);
        return plain.StartsWith(@"\\", StringComparison.Ordinal) ? @"\\?\UNC\" + plain[2..] : @"\\?\" + plain;
    }

    static string Plain(FilePath path)
    {
        if (path.Text.Contains('\\')) throw new ArgumentException($"'{path}' holds '\\' in a name, which Windows reads as a separator", nameof(path));
        var text = path.Text.Replace('/', '\\');
        if (text.StartsWith('\\') && !text.StartsWith(@"\\", StringComparison.Ordinal))
            throw new ArgumentException($"'{path}' is under the root '/', which is no place on Windows", nameof(path));
        if (text.IndexOf(':', text.Length > 1 && text[1] == ':' ? 2 : 0) >= 0)
            throw new ArgumentException($"'{path}' holds ':' in a name, which on Windows names a stream of another file", nameof(path));
        return text;
    }
}
