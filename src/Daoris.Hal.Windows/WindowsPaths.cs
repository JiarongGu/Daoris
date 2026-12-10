namespace Daoris.Hal.Windows;

/// <summary>Windows' spelling of a path: either separator, `.` and `..` resolved, the `\\?\` and `\\?\UNC\` prefixes read
/// through. A path under the root `/` names no place on Windows (the system would read it on whatever drive is current), a
/// name holding `:` names a stream of another file (`a:b` is the stream `b` of `a`), and one holding `\` would be read as two
/// names, so writing refuses them.</summary>
public sealed class WindowsPaths : IPaths
{
    public bool FoldsCase => true;

    public FilePath FromSystem(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var s = text.Replace('\\', '/');
        if (s.StartsWith("//?/UNC/", StringComparison.OrdinalIgnoreCase)) s = "//" + s[8..];
        else if (s.StartsWith("//?/", StringComparison.Ordinal) || s.StartsWith("//./", StringComparison.Ordinal)) s = s[4..];
        var rootEnd = RootEnd(s);
        if (rootEnd < 0) return FilePath.Parse(s);   // refused there
        var names = new List<string>();
        foreach (var name in s[rootEnd..].Split('/'))
        {
            if (name is "" or ".") continue;
            if (name != "..") names.Add(name);
            else if (names.Count == 0) throw new ArgumentException($"'{text}' names no absolute place: it climbs above its root", nameof(text));
            else names.RemoveAt(names.Count - 1);
        }
        return FilePath.Parse(s[..rootEnd] + "/" + string.Join('/', names));
    }

    public string ToSystem(FilePath path) => Plain(path);

    /// <summary>Where the root of a '/'-spelled absolute path ends (a drive, a share with its name, or `/`); -1 for none.</summary>
    static int RootEnd(string s)
    {
        if (s.Length >= 3 && char.IsAsciiLetter(s[0]) && s[1] == ':' && s[2] == '/') return 2;
        if (!s.StartsWith("//", StringComparison.Ordinal)) return s.StartsWith('/') ? 0 : -1;
        var server = s.IndexOf('/', 2);
        if (server < 3 || server + 1 >= s.Length || s[server + 1] == '/') return -1;
        var share = s.IndexOf('/', server + 1);
        return share < 0 ? s.Length : share;
    }

    /// <summary>The verbatim spelling (`\\?\`), for files: what the path value says is what the system reads, no trailing dot
    /// or space trimmed, no length limit.</summary>
    internal static string Verbatim(FilePath path)
    {
        var plain = Plain(path);
        return plain.StartsWith(@"\\", StringComparison.Ordinal) ? @"\\?\UNC\" + plain[2..] : @"\\?\" + plain;
    }

    /// <summary>The plain spelling, for what takes no verbatim form (a process's working folder).</summary>
    internal static string Plain(FilePath path)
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
