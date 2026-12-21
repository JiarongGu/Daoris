using System.Text;
using System.Text.Json;
using Daoris.Hal.Protocol;

namespace Daoris.Copies;

/// <summary>A project's own lasting repository, outside the copies Copies takes back. Git alone records how far its
/// making got: the same workspace, name and declaration continue or find it, and anything else already there is left alone.</summary>
sealed class Projects(Programs programs, RecordWrites writes, string root)
{
    const string Declaration = "daoris.json", Main = "refs/heads/main";

    public async Task<string> InitAsync(string? workspace, string name, string declaration, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrEmpty(workspace);
        if (!CopyClient.IsProjectName(name))
            throw new ArgumentException($"Expected a single repository name, not {name}");
        using (var parsed = JsonDocument.Parse(declaration))
            if (parsed.RootElement.ValueKind != JsonValueKind.Object) throw new ArgumentException("Expected daoris.json as a JSON object");
        // Workspace names are ordinal, even on a case-insensitive disk. Removing a registration leaves its history here.
        var folder = $"{root}/{CopyFiles.Hash(workspace)}/{name}";
        var bytes = Encoding.UTF8.GetBytes(declaration);
        Programs.Check(await programs.Hal.CreateFolderAsync(folder, writes.Deadline, cancel: ct));
        using var files = await programs.OpenAsync(folder, ct, write: true);
        // Until its own .git exists, Git run in the folder would answer for a repository around it.
        var git = await files.StatAsync(".git");
        if (git is null || git is { Folder: true, Link: false } && (await files.ListAsync(".git")).Count == 0)
        {
            await OnlyOursAsync(files, folder, bytes, ct);
            await programs.Git(folder, ct, "init", "--quiet", "-b", "main");
        }
        else if (git is not { Folder: true, Link: false } || await programs.Git(folder, ct, "rev-parse", "--git-dir") != ".git")
            throw new IOException($"{folder} holds Git data of another kind");
        else if (await programs.Matches(folder, ct, "rev-parse", "--verify", "--quiet", $"{Main}^{{commit}}"))
        {
            // Later work changes what main holds. Only the first commit says whose repository this is.
            var start = await programs.Git(folder, ct, "rev-list", "--first-parent", "--max-parents=0", Main);
            var blob = await programs.BlobAsync(folder, ct, input: bytes);
            if (await programs.Git(folder, ct, "ls-tree", "--full-tree", start) != $"100644 blob {blob}\t{Declaration}")
                throw new IOException($"{folder} already holds another repository");
            return folder;
        }
        else if (await programs.Git(folder, ct, "for-each-ref") != "" || await programs.Git(folder, ct, "symbolic-ref", "HEAD") != Main)
            throw new IOException($"{folder} holds Git data Daoris did not write");
        else await OnlyOursAsync(files, folder, bytes, ct);

        if (await files.StatAsync(Declaration) is null) await files.WriteWholeAsync(Declaration, bytes, ct);
        // Built from the declaration alone, so nothing else in the folder can enter the first commit.
        var made = await programs.Feed(folder, declaration, ct, "hash-object", "-w", "--stdin");
        var tree = await programs.Feed(folder, $"100644 blob {made}\t{Declaration}\n", ct, "mktree");
        var commit = await programs.Git(folder, ct, "-c", "user.name=Daoris", "-c", "user.email=daoris@daoris.invalid",
            "commit-tree", tree, "-m", "Start the project");
        await programs.Git(folder, ct, "read-tree", commit);
        await programs.Git(folder, ct, "update-ref", "--no-deref", Main, commit, new string('0', commit.Length));
        return folder;
    }

    // An earlier attempt leaves at most its .git and the same declaration.
    static async Task OnlyOursAsync(ILease files, string folder, byte[] bytes, CancellationToken ct)
    {
        foreach (var (path, entry) in await files.ListAsync())
        {
            if (path == ".git") continue;
            if (path == Declaration && entry is { Folder: false, Link: false } &&
                (await files.ReadAsync(path, ct) ?? []).AsSpan().SequenceEqual(bytes)) continue;
            throw new IOException($"{folder} already holds {path}");
        }
    }
}
