namespace Daoris.Hal.Windows;

/// <param name="nativeSite">The site whose own files a folder is among, by who knows the sites (<see cref="IPaths.NativeSite"/>).</param>
public sealed class WindowsPaths(Func<string, string?>? nativeSite = null) : IPaths
{
    public StringComparer FolderComparer => StringComparer.OrdinalIgnoreCase;

    public string Portable(string text) => text.Replace('\\', '/');

    public string? NativeSite(string folder) => nativeSite?.Invoke(folder);

    public FilePath FromSystem(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Contains('\0')) return FilePath.Parse(text);   // Parse refuses it: a NUL ends the string Windows reads
        var s = Portable(text);
        var verbatim = s.StartsWith("//?/", StringComparison.Ordinal);
        if (s.StartsWith("//?/UNC/", StringComparison.OrdinalIgnoreCase)) s = "//" + s[8..];
        else if (verbatim) s = s[4..];
        var rootEnd = RootEnd(s);
        if (rootEnd == 0) throw new ArgumentException($"'{text}' names no absolute place: it is on whatever drive is current", nameof(text));
        if (rootEnd < 0) return FilePath.Parse(s);   // Parse refuses it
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

    /// <summary>0 for the root `/`, -1 for none.</summary>
    static int RootEnd(string s)
    {
        if (s.Length >= 3 && char.IsAsciiLetter(s[0]) && s[1] == ':' && s[2] == '/') return 2;
        if (!s.StartsWith("//", StringComparison.Ordinal)) return s.StartsWith('/') ? 0 : -1;
        var server = s.IndexOf('/', 2);
        if (server < 3 || server + 1 >= s.Length || s[server + 1] == '/') return -1;
        var share = s.IndexOf('/', server + 1);
        return share < 0 ? s.Length : share;
    }

    internal static string Readable(FilePath path)
    {
        for (FilePath? at = path; at is { IsRoot: false } place; at = place.Parent)
            if (place.Name.EndsWith('.') || place.Name.EndsWith(' '))
                throw new ArgumentException($"'{path}' holds a name ending in a dot or a space, which a program of Windows reads without it", nameof(path));
        return Plain(path);
    }

    /// <summary>The spelling the system's own calls take as written, at any length. No program is handed it.</summary>
    public static string Verbatim(FilePath path)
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
