namespace Daoris.Hal.Windows;

/// <summary>Finding a program as Windows' shell would, on the environment given, with no system call of its own: what is a
/// file is asked of the caller. A name with a folder in it is a path from the working folder; a bare name is looked for
/// in each fully qualified folder of PATH, never the working folder. In each place the name is taken as written, and,
/// unless its extension is one of PATHEXT, with each of PATHEXT in order.</summary>
static class ProgramSearch
{
    public static string? Find(string program, IReadOnlyDictionary<string, string> environment, string folder, Func<string, bool> isFile)
    {
        var extensions = (Variable(environment, "PATHEXT") ?? ".COM;.EXE;.BAT;.CMD").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var exact = extensions.Contains(Path.GetExtension(program), StringComparer.OrdinalIgnoreCase);
        IEnumerable<string> places = program.IndexOfAny(['\\', '/']) >= 0 || Path.IsPathRooted(program)
            ? [Path.GetFullPath(program, folder)]
            : (Variable(environment, "PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(p => p.Trim('"')).Where(Path.IsPathFullyQualified).Select(p => Path.Combine(p, program));
        foreach (var place in places)
        {
            if (isFile(place)) return place;
            if (!exact)
                foreach (var extension in extensions)
                    if (isFile(place + extension)) return place + extension;
        }
        return null;
    }

    static string? Variable(IReadOnlyDictionary<string, string> environment, string name) =>
        environment.FirstOrDefault(e => string.Equals(e.Key, name, StringComparison.OrdinalIgnoreCase)).Value;
}
