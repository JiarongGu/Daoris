namespace Daoris.Hal;

/// <summary>One printed form is one value, compared ordinally: names differing in case are two values, though one file where a system folds case.</summary>
public readonly record struct FilePath
{
    readonly int rootLength;

    FilePath(string text, int rootLength) => (Text, this.rootLength) = (text, rootLength);

    public string Text { get; }

    public bool IsRoot => Text.Length == rootLength;

    /// <summary>The last name; empty at a root.</summary>
    public string Name => IsRoot ? "" : Text[(Text.LastIndexOf('/') + 1)..];

    public FilePath? Parent
    {
        get
        {
            if (IsRoot) return null;
            var last = Text.LastIndexOf('/');
            return new FilePath(last < rootLength ? Text[..rootLength] : Text[..last], rootLength);
        }
    }

    /// <summary>Refuses what names no absolute place, a name `.` or `..` and a NUL; a backslash is a character of a name, so `C:\a` is a drive with no root.</summary>
    public static FilePath Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Contains('\0')) throw Refused(text, "it holds a NUL");
        var s = text;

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
            if (parts[0] is "." or "?") throw Refused(text, "it names a device, not a share");
            (root, rest) = ($"//{parts[0]}/{parts[1]}/", parts.Length == 3 ? parts[2] : "");
        }
        else if (s.StartsWith('/')) (root, rest) = ("/", s[1..]);
        else throw Refused(text, "it is relative");

        return new FilePath(root + Names(text, rest), root.Length);
    }

    /// <summary>Refuses a rooted path, a NUL or nothing, and names by the rules of <see cref="Parse"/>.</summary>
    public static FilePath operator /(FilePath folder, string relative)
    {
        if (relative.Contains('\0')) throw Refused(relative, "it holds a NUL");
        if (relative.StartsWith('/') || relative.Length >= 2 && relative[1] == ':') throw Refused(relative, "it is rooted");
        var joined = Names(relative, relative);
        if (joined.Length == 0) throw Refused(relative, "it names nothing");
        return new FilePath(folder.IsRoot ? folder.Text + joined : folder.Text + "/" + joined, folder.rootLength);
    }

    static string Names(string text, string rest)
    {
        var names = rest.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (names.Any(n => n is "." or "..")) throw Refused(text, "a name is `.` or `..`");
        return string.Join('/', names);
    }

    /// <summary>The folder itself counts as under it; never across roots.</summary>
    public bool IsUnder(FilePath folder) =>
        rootLength == folder.rootLength
        && (Text == folder.Text || Text.StartsWith(folder.Text, StringComparison.Ordinal) && (folder.IsRoot || Text[folder.Text.Length] == '/'));

    /// <summary>Empty for the folder itself.</summary>
    public string RelativeTo(FilePath folder)
    {
        if (!IsUnder(folder)) throw new ArgumentException($"'{Text}' is not under '{folder.Text}'", nameof(folder));
        return Text == folder.Text ? "" : Text[(folder.IsRoot ? folder.Text.Length : folder.Text.Length + 1)..];
    }

    public override string ToString() => Text;

    static ArgumentException Refused(string text, string why) => new($"'{text}' names no absolute place: {why}", nameof(text));
}
