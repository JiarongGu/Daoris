using System.Text;
using Daoris.Hal.Protocol;
using Daoris.Repositories;

namespace Daoris.Copies;

/// <summary>What every Git is told about one checkout, Daoris's own and that of a program, on Windows and in WSL alike. The two differ by default in the
/// line endings they write and in what they note of a file, so a checkout one of them left unchanged reads as changed to the other. The settings are in
/// a file beside the checkout, and Git reads it only while it has that checkout's registration open. A repository a program goes on to keeps its own.</summary>
public static class CopySettings
{
    internal static string Beside(string copy) => $"{copy}.gitconfig";

    /// <summary>The setting that leads Git to the file, for a folder that is a checkout of Daoris's or lies in one. A checkout made without a file has
    /// nothing there to read, which Git takes as nothing said.</summary>
    internal static (string Key, string File)? For(string folder)
    {
        var parts = folder.Split('/');
        // Daoris can itself run in a checkout and make others below it: the innermost is the one Git opens.
        for (var i = parts.Length - 1; i > 0; i--)
        {
            // A checkout on its way out is still the one it was.
            var id = parts[i].EndsWith(".trash", StringComparison.Ordinal) ? parts[i][..^6] : parts[i];
            if (parts[i - 1].EndsWith("copies", StringComparison.Ordinal) && Guid.TryParseExact(id, "N", out _))
                // Git compares the end of the registration's path, so no system's spelling of the repository is in it.
                return ($"includeIf.gitdir:worktrees/{id}.path", Beside(string.Join('/', [.. parts[..i], id])));
        }
        return null;
    }

    /// <summary>The variables of a program that starts in a folder, a checkout of Daoris's or any other (<see cref="GitRoot.ForProgramAsync"/>).</summary>
    public static Task<IReadOnlyDictionary<string, string>> ForProgramAsync(HalClient hal, ProgramEnvironment system, string folder,
        IReadOnlyDictionary<string, string> environment, DateTimeOffset by, CancellationToken ct) =>
        GitRoot.ForProgramAsync(hal, system, folder, environment, For(folder), by, ct);

    /// <summary>Settles them before Git first writes the checkout's files. What the repository's own configuration sets is the same for every Git that
    /// opens it, and stands.</summary>
    internal static async Task WriteAsync(Folders folders, GitPrograms git, RepositoryCalls repositories, CopyLease copy, CancellationToken ct)
    {
        var own = await repositories.AskAsync(copy.Repository, repo => repo.LocalKeysAsync(ct), ct);
        var text = new StringBuilder("[core]\n");
        // Text is written with LF, and saved with LF even where a program of Windows wrote CRLF. An ending .gitattributes names comes first. Either
        // conversion would pass over an ending the repository's configuration names, so there it is off.
        if (!own.Contains("core.autocrlf")) text.Append($"\tautocrlf = {(own.Contains("core.eol") ? "false" : "input")}\n");
        // Size and time in whole seconds. The rest each system notes differently, and Git would read every file again after each hand-over.
        if (!own.Contains("core.checkstat")) text.Append("\tcheckStat = minimal\n");
        // On a drive of Windows neither system sees a script's executable bit as it is, and Windows' Git writes a link as a file unless it was set up
        // otherwise, which the one in WSL would save as a change of kind. In WSL's own folders its Git sees and writes both, so there only the Git that
        // comes in by the share is told not to look (GitRoot).
        if (!copy.Path.StartsWith("//", StringComparison.Ordinal))
        {
            text.Append("\tfileMode = false\n");
            if (!own.Contains("core.symlinks") && !await git.WritesLinksAsync(copy.Repository, ct)) text.Append("\tsymlinks = false\n");
        }
        var at = copy.Path.LastIndexOf('/');
        using var home = await folders.OpenAsync(copy.Path[..at], ct, write: true);
        await home.WriteWholeAsync(Beside(copy.Path[(at + 1)..]), Encoding.UTF8.GetBytes(text.ToString()), ct);
    }
}
