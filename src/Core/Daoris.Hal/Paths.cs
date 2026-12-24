namespace Daoris.Hal;

public interface IPaths
{
    /// <summary>Compare printed folder names for ownership on this system. FilePath values remain ordinal.</summary>
    StringComparer FolderComparer { get; }

    /// <summary>Spell separators in native input, including relative tool output.</summary>
    string Portable(string text) => text;

    string Folder(string text) => FilePath.Parse(Portable(text)).Text;

    /// <summary>The site whose own files this path names. A drive another site can also reach stays here.</summary>
    string? NativeSite(string folder) => null;

    /// <summary>Record a file once in the spelling of the session. Keep an unrecognised tool label as given.</summary>
    string ReportedFile(string folder, string text)
    {
        var path = Portable(text);
        if (path.StartsWith("./", StringComparison.Ordinal)) return path[2..];
        if (path.StartsWith('/') || path.Length > 1 && path[1] == ':')
        {
            try { return FromSystem(text).RelativeTo(FilePath.Parse(folder), FolderComparer) ?? path; }
            catch (ArgumentException) { }
        }
        return path;
    }

    /// <summary>Refuses with an <see cref="ArgumentException"/> what names no absolute place, as <see cref="FilePath.Parse"/> does.</summary>
    FilePath FromSystem(string text);

    /// <summary>Refuses a value a program would read as another place, or the system cannot carry.</summary>
    string ToSystem(FilePath path);
}
