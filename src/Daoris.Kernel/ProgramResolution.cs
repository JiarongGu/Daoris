using System.Text.RegularExpressions;

namespace Daoris.Kernel;

/// <summary>Turns the program a spec names into a file Windows can start without a shell: an npm-installed program becomes node
/// plus its script, a bare name only an .exe found on PATH.</summary>
public static partial class ProgramResolution
{
    [GeneratedRegex("\"%dp0%\\\\(?<script>[^\"]+?\\.(?:js|mjs|cjs))\"", RegexOptions.IgnoreCase)]
    private static partial Regex ShimScript();

    public static (string File, IReadOnlyList<string> Arguments) Resolve(string program, IReadOnlyList<string> arguments,
        string? path, string workingDirectory)
    {
        var hasDirectory = program.Contains('\\') || program.Contains('/');
        if (!hasDirectory && Path.GetExtension(program).Length == 0)
        {
            if (OnPath(program + ".exe", path) is { } exe) return (exe, arguments);
            if (OnPath(program + ".cmd", path) is { } shim) return FromShim(shim, program, arguments, path);
            throw new FileNotFoundException($"'{program}' is not an .exe or an npm program on PATH", program);
        }

        var full = hasDirectory ? Path.GetFullPath(program, workingDirectory) : OnPath(program, path) ?? program;
        if (!File.Exists(full)) throw new FileNotFoundException($"'{program}' does not exist", program);
        return Path.GetExtension(full).ToLowerInvariant() switch
        {
            ".cmd" or ".bat" => FromShim(full, program, arguments, path),
            ".js" or ".mjs" or ".cjs" => (Node(path), [full, .. arguments]),
            _ => (full, arguments),
        };
    }

    static (string, IReadOnlyList<string>) FromShim(string shim, string program, IReadOnlyList<string> arguments, string? path)
    {
        var match = ShimScript().Match(File.ReadAllText(shim));
        var script = match.Success ? Path.Combine(Path.GetDirectoryName(shim)!, match.Groups["script"].Value) : null;
        if (script is null || !File.Exists(script))
            throw new FileNotFoundException($"'{program}' is a script shim with no npm program behind it ({shim})", program);
        var local = Path.Combine(Path.GetDirectoryName(shim)!, "node.exe");
        return (File.Exists(local) ? local : Node(path), [script, .. arguments]);
    }

    static string Node(string? path) =>
        OnPath("node.exe", path) ?? throw new FileNotFoundException("node is not on PATH", "node");

    static string? OnPath(string file, string? path) =>
        (path ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(folder => Path.Combine(folder.Trim('"'), file))
            .FirstOrDefault(File.Exists);
}
