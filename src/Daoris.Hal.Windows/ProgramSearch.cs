namespace Daoris.Hal.Windows;

/// <summary>Finding a program as Windows' shell would, on the environment given, with no system call of its own: what is a
/// file is asked of the caller. A name with a folder in it is a path from the working folder; a bare name is looked for
/// in each fully qualified folder of PATH (a quoted entry may hold a semicolon), never the working folder. A name whose
/// extension is one of PATHEXT is taken as written; any other is taken with each of PATHEXT in order, so a launcher
/// beside a file of its name with no extension (npm's shell script beside its .cmd) is what runs. Only where none of
/// those is found does the file named as written count, to be refused as not runnable rather than missing.</summary>
static class ProgramSearch
{
    public static string? Find(string program, IReadOnlyDictionary<string, string> environment, string folder, Func<string, bool> isFile)
    {
        var pathext = Variable(environment, "PATHEXT");
        var extensions = (string.IsNullOrWhiteSpace(pathext) ? ".COM;.EXE;.BAT;.CMD" : pathext).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var exact = extensions.Contains(Path.GetExtension(program), StringComparer.OrdinalIgnoreCase);
        List<string> places;
        if (program.IndexOfAny(['\\', '/']) >= 0 || Path.IsPathRooted(program))
            try { places = [Path.GetFullPath(program, folder)]; }
            catch (Exception e) when (e is ArgumentException or PathTooLongException or NotSupportedException) { return null; }   // no system takes it
        else
            places = [.. Entries(Variable(environment, "PATH") ?? "").Where(Path.IsPathFullyQualified).Select(p => Path.Combine(p, program))];

        string? named = null;
        foreach (var place in places)
        {
            if (exact)
            {
                if (isFile(place)) return place;
                continue;
            }
            foreach (var extension in extensions)
                if (isFile(place + extension)) return place + extension;
            named ??= isFile(place) ? place : null;
        }
        return named;
    }

    // PATH's entries: parted at each semicolon outside quotes, the quotes taken off.
    static IEnumerable<string> Entries(string path)
    {
        var entry = new System.Text.StringBuilder();
        var quoted = false;
        foreach (var c in path + ";")
        {
            if (c == '"') quoted = !quoted;
            else if (c == ';' && !quoted)
            {
                if (entry.ToString().Trim() is { Length: > 0 } done) yield return done;
                entry.Clear();
            }
            else entry.Append(c);
        }
    }

    static string? Variable(IReadOnlyDictionary<string, string> environment, string name) =>
        environment.FirstOrDefault(e => string.Equals(e.Key, name, StringComparison.OrdinalIgnoreCase)).Value;
}
