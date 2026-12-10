namespace Daoris.Hal;

/// <summary>An absolute place in one spelling on every system: '/' between names, under a root that is a drive (`C:/`), a
/// share (`//server/share/`) or `/`. Every spelling of one place parses to one value, compared ordinally; a name differing
/// only in case is another value, and the files' true name says whether two are one file. Each system's implementation
/// turns it back into its own spelling.</summary>
public readonly record struct FilePath
{
    readonly int rootLength;

    FilePath(string text, int rootLength) => (Text, this.rootLength) = (text, rootLength);

    public string Text { get; }

    public bool IsRoot => Text.Length == rootLength;

    /// <summary>The last name; empty at a root.</summary>
    public string Name => IsRoot ? "" : Text[(Text.LastIndexOf('/') + 1)..];

    /// <summary>The folder holding it; none for a root.</summary>
    public FilePath? Parent
    {
        get
        {
            if (IsRoot) return null;
            var last = Text.LastIndexOf('/');
            return new FilePath(last < rootLength ? Text[..rootLength] : Text[..last], rootLength);
        }
    }

    /// <summary>Parses a system's spelling of an absolute place: either separator, `.` and `..` resolved, repeated and
    /// trailing separators dropped, a drive letter in upper case, the `\\?\` and `\\?\UNC\` prefixes read through.
    /// What names no absolute place (relative, a bare drive, a share with no name, a climb above the root) is refused, as
    /// a NUL is, which a system's call reads as the path's end: another place.</summary>
    public static FilePath Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Contains('\0')) throw Refused(text, "it holds a NUL");
        var s = text.Replace('\\', '/');
        if (s.StartsWith("//?/UNC/", StringComparison.OrdinalIgnoreCase)) s = "//" + s[8..];
        else if (s.StartsWith("//?/", StringComparison.Ordinal) || s.StartsWith("//./", StringComparison.Ordinal)) s = s[4..];

        string root, rest;
        if (s.Length >= 2 && char.IsAsciiLetter(s[0]) && s[1] == ':')
        {
            if (s.Length == 2 || s[2] != '/') throw Refused(text, "a drive with no root is relative to that drive's folder");
            (root, rest) = (char.ToUpperInvariant(s[0]) + ":/", s[3..]);
        }
        else if (s.StartsWith("//", StringComparison.Ordinal))
        {
            var parts = s[2..].Split('/', 3);
            if (parts.Length < 2 || parts[0].Length == 0 || parts[1].Length == 0) throw Refused(text, "a share needs a server and a name");
            (root, rest) = ($"//{parts[0]}/{parts[1]}/", parts.Length == 3 ? parts[2] : "");
        }
        else if (s.StartsWith('/')) (root, rest) = ("/", s[1..]);
        else throw Refused(text, "it is relative");

        var names = new List<string>();
        foreach (var name in rest.Split('/'))
        {
            if (name is "" or ".") continue;
            if (name != "..") names.Add(name);
            else if (names.Count == 0) throw Refused(text, "it climbs above its root");
            else names.RemoveAt(names.Count - 1);
        }
        return new FilePath(root + string.Join('/', names), root.Length);
    }

    /// <summary>The place a relative path names inside this folder; a rooted path, a climb (`..`), a NUL or nothing is refused.</summary>
    public static FilePath operator /(FilePath folder, string relative)
    {
        if (relative.Contains('\0')) throw Refused(relative, "it holds a NUL");
        var s = relative.Replace('\\', '/');
        if (s.StartsWith('/') || s.Length >= 2 && s[1] == ':') throw Refused(relative, "it is rooted");
        var names = s.Split('/', StringSplitOptions.RemoveEmptyEntries).Where(n => n != ".").ToArray();
        if (names.Contains("..")) throw Refused(relative, "it climbs out of its folder");
        if (names.Length == 0) throw Refused(relative, "it names nothing");
        var joined = string.Join('/', names);
        return new FilePath(folder.IsRoot ? folder.Text + joined : folder.Text + "/" + joined, folder.rootLength);
    }

    /// <summary>Whether this is the folder itself or inside it; never across roots (the root `/` holds no share).</summary>
    public bool IsUnder(FilePath folder) =>
        rootLength == folder.rootLength
        && (Text == folder.Text || Text.StartsWith(folder.Text, StringComparison.Ordinal) && (folder.IsRoot || Text[folder.Text.Length] == '/'));

    /// <summary>This place's names below the folder, '/' between them; empty for the folder itself.</summary>
    public string RelativeTo(FilePath folder)
    {
        if (!IsUnder(folder)) throw new ArgumentException($"'{Text}' is not under '{folder.Text}'", nameof(folder));
        return Text == folder.Text ? "" : Text[(folder.IsRoot ? folder.Text.Length : folder.Text.Length + 1)..];
    }

    public override string ToString() => Text;

    static ArgumentException Refused(string text, string why) => new($"'{text}' names no absolute place: {why}", nameof(text));
}
