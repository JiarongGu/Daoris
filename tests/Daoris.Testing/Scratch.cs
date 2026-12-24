using System.Diagnostics;
using System.Text.RegularExpressions;

namespace Daoris.Testing;

/// <summary>A folder of a test's own in the worktree's ignored fixtures, named with the process that made it. A process that was ended clears
/// nothing, and one that loaded a library from its folder cannot remove it, so the next process to make a folder here removes what ended ones left.</summary>
public sealed partial class Scratch : IDisposable
{
    static readonly HashSet<string> looked = [];

    public string Path { get; }

    public Scratch(string prefix = "")
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(System.IO.Path.Combine(root, "Daoris.Rebuild.slnx")))
            root = System.IO.Path.GetDirectoryName(root) ?? throw new DirectoryNotFoundException("No worktree above test output");
        Path = Directory.CreateDirectory(System.IO.Path.Combine(root, "_fixtures", $"{prefix}{Guid.NewGuid():N}.scratch-{Environment.ProcessId}")).FullName;
        var beside = System.IO.Path.GetDirectoryName(Path)!;
        lock (looked) if (!looked.Add(beside)) return;
        foreach (var folder in Directory.EnumerateDirectories(beside, "*.scratch-*"))
            if (Mark().Match(folder) is { Success: true } mark && int.TryParse(mark.Groups[1].ValueSpan, out var pid) && !Runs(pid))
                Remove(folder);
    }

    [GeneratedRegex(@"[0-9a-f]{32}\.scratch-(\d+)$")]
    private static partial Regex Mark();

    static bool Runs(int process)
    {
        try { using (Process.GetProcessById(process)) return true; }
        catch (ArgumentException) { return false; }
    }

    static void Remove(string folder)
    {
        try { Directory.Delete(folder, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public string Sub(string name) => System.IO.Path.Combine(Path, name);

    public void Dispose() => Remove(Path);
}
