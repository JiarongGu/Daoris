using System.Text;
using System.Text.Json;
using Daoris.Hal.Protocol;
using Daoris.Kernel;
using Daoris.Passages;
using Daoris.Repositories;

namespace Daoris.Copies;

/// <summary>A project's own lasting repository, outside the copies Copies takes back. Git alone records how far its
/// making got: the same workspace, name and declaration continue or find it, and anything else already there is left alone.</summary>
sealed class Projects(Folders folders, GitPrograms git, RepositoryCalls repositories, RecordWrites writes, string root)
{
    const string Declaration = "daoris.json", Line = "main", Main = "refs/heads/" + Line;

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
        await folders.CreateAsync(folder, ct);
        using var files = await folders.OpenAsync(folder, ct, write: true);
        var change = new RepositoryChanges(git, folder);
        // Until its own .git exists, Git run in the folder would answer for a repository around it.
        var made = await files.StatAsync(".git");
        if (made is null || made is { Folder: true, Link: false } && (await files.ListAsync(".git")).Count == 0)
        {
            await OnlyOursAsync(files, folder, bytes, ct);
            await change.InitAsync(Line, ct);
        }
        else if (made is not { Folder: true, Link: false } || !await repositories.OwnsAsync(folder, ct))
            throw new IOException($"{folder} holds Git data of another kind");
        else if (await repositories.AskAsync(folder, r => r.ReferencesAsync("refs", ct), ct) is var references && references.Contains(Main))
        {
            // Later work changes what main holds. Only the first commit says whose repository this is.
            var start = await repositories.BeginningAsync(folder, Main, ct);
            if (await repositories.AskAsync(folder, r => r.FilesAsync(start, 1, ct), ct) is not [(Declaration, "100644", var kept)] ||
                kept != GitBlob.Id(bytes, kept.Length))
                throw new IOException($"{folder} already holds another repository");
            return folder;
        }
        else if (references.Count > 0 || (await repositories.AskAsync(folder, r => r.HeadAsync(ct), ct)).Branch != Line)
            throw new IOException($"{folder} holds Git data Daoris did not write");
        else await OnlyOursAsync(files, folder, bytes, ct);

        if (await files.StatAsync(Declaration) is null) await files.WriteWholeAsync(Declaration, bytes, ct);
        // Built from the declaration alone, so nothing else in the folder can enter the first commit.
        var commit = await repositories.AddAsync(folder, RepositoryCalls.Folder(folder), async r =>
        {
            var tree = await r.AddTreeAsync(null, [(Declaration, "100644", await r.AddBlobAsync(bytes, ct))], ct);
            return await r.AddCommitAsync(tree, [], "Start the project", Worktrees.By(writes.Clock), ct);
        }, ct);
        await new Checkout(git, folder).StageAsync(commit, ct);
        await change.CreateAsync(Main, commit, ct);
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
