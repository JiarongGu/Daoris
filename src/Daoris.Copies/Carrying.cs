using System.Text;
using System.Text.Json;
using Daoris.Hal.Protocol;
using Daoris.Kernel;
using Daoris.Repositories;

namespace Daoris.Copies;

/// <summary>A folder Copies gave out in an earlier home, by the last word of its record, and the identity it had there. <paramref name="Goes"/> says whether it is a task's, which
/// comes along: what a reader or a check was given is made anew for the next one. The task still works in it while it is <paramref name="Held"/>. Otherwise it was given back,
/// with this <paramref name="Return"/>, and only its clearing was owed.</summary>
public sealed record LeftCopy(CopyLease Copy, string? Identity, bool Goes, bool Held, CopyReturn? Return);

public sealed partial class CopiesService
{
    /// <summary>What a home still has out, from the facts of its record in their order (note 227).</summary>
    public static IReadOnlyList<LeftCopy> Left(IEnumerable<Message> facts)
    {
        var last = new Dictionary<string, (string Kind, Occupant State)>();
        foreach (var fact in facts.Where(f => Member.Publications.Contains(f.Kind))) last[fact.Subject] = (fact.Kind, JsonSerializer.Deserialize<Occupant>(fact.Body, Wire)!);
        return [.. last.Values.Where(o => o.Kind != Removed).Select(o => new LeftCopy(o.State.Copy, o.State.Identity,
            o.State.TaskOwned && o.Kind is Held or Returning or Saved, o.Kind == Held, o.State.Return))];
    }

    /// <summary>The word that a home has this one no more. It was not brought along, so nothing here is ever to clear it. Its return is over too: whoever had it can ask for that
    /// once more after a restart, and is told what came of it.</summary>
    public static Message Forgotten(LeftCopy left) => new(Removed, left.Copy.Id)
        { Body = JsonSerializer.Serialize(new Occupant(left.Copy, Return: (left.Return ?? new(left.Copy.Id, null, [])) with { Pending = null }), Wire) };
}

/// <summary>Gives a checkout of an earlier home a second one of this home's own (note 227): another registration, on another branch from the same commit, with the same index and
/// whatever Git was in the middle of. The first keeps its own, so neither home can move the other's. The caller brings the files, but for those another system keeps.</summary>
public sealed class CheckoutCarrier
{
    readonly Folders folders;
    readonly Registration registration;
    readonly RepositoryCalls repositories;
    readonly Worktrees trees;
    readonly GitPrograms git;
    readonly Dictionary<string, string> tips = [];

    public CheckoutCarrier(Handle handle, TimeProvider clock, TimeSpan lease, Func<string, string> portable, Func<string, string?>? nativeSite = null)
    {
        var writes = new RecordWrites(handle, clock, lease, TimeSpan.FromMilliseconds(100));
        git = new(new(writes, new Inbox(writes).ToldAsync), CopySettings.For, nativeSite: nativeSite);
        (folders, repositories) = (new(new(handle), writes, portable), new(git));
        registration = new(folders);
        trees = new(folders, registration, git, repositories, writes);
    }

    /// <summary>Where the repository keeps this checkout: its index, the commit it is on and what was begun there.</summary>
    public static string RegistrationOf(CopyLease copy) => Registration.Of(copy);

    /// <summary>Makes the checkout <paramref name="to"/>, without its files, as <paramref name="from"/> stands by its <paramref name="registered"/> folder, and gives the branch it is
    /// on. Refused, with nothing made, where the first is not ours any more or holds what no copy can keep.</summary>
    public async Task<CopyLease> RegisterAsync(CopyLease from, string registered, CopyLease to, CancellationToken ct)
    {
        using var first = await folders.OpenAsync(registered, ct);
        if (await TextAsync(first, "locked", ct) != Registration.Reason(from)) throw new IOException($"{registered} is not this checkout's any more.");
        if (await first.StatAsync("index.lock") is not null) throw new IOException($"A Git was at work in it. {registered}/index.lock is still there.");
        if (await first.StatAsync("modules") is { Folder: true }) throw new IOException($"It has submodules checked out, which no copy keeps. {registered}/modules");
        var head = await TextAsync(first, "HEAD", ct);
        var on = head.StartsWith("ref: ", StringComparison.Ordinal) ? head["ref: ".Length..] : null;
        // Only one checkout can be on a branch. Whatever else the first had gone to, the second stands on the commit alone.
        Task<string> Commit(string reference) => repositories.AskAsync(to.Repository, r => r.CommitAsync(reference, ct), ct);
        var commit = on is null ? head : await Commit(on);
        var tip = from.Branch is { } own ? await Commit(Worktrees.Branch(own)) : commit;
        to = to with { Branch = from.Branch is { } name ? await trees.UnusedAsync(to.Repository, name, ct) : null };
        await folders.CreateAsync(Folders.Parent(to.Path), ct);
        // Where another system keeps the files it needs a Git of its own, and is refused without one before anything is made.
        await git.KeptElsewhereAsync(Folders.Parent(to.Path), ct);
        tips[to.Id] = tip;
        try
        {
            await trees.RegisterAsync(to, tip, ct);
            using var second = await folders.OpenAsync(Registration.Of(to), ct, write: true);
            await BringAsync(first, second, "", from, to, ct);
            if (from.Branch is null || on != Worktrees.Branch(from.Branch)) await second.WriteWholeAsync("HEAD", Encoding.UTF8.GetBytes(commit + "\n"), ct);
            return to;
        }
        catch
        {
            await ForgetAsync(to, CancellationToken.None);
            throw;
        }
    }

    /// <summary>Brings the files of the folder named <paramref name="from"/>, which stands beside this checkout, where another system keeps both. That one copies them, since a share
    /// shows neither a link nor who may run a script. False where this system keeps them, and the caller brings them.</summary>
    public async Task<bool> BringThereAsync(string from, CopyLease to, CancellationToken ct)
    {
        if (!await git.KeptElsewhereAsync(Folders.Parent(to.Path), ct)) return false;
        await git.DeclaredAsync(to.Path, ["/bin/sh", "-ec", """
            for file in "../$1"/* "../$1"/.[!.]* "../$1"/..?*; do
                if [ "$file" = "../$1/.git" ]; then continue; fi
                if [ -e "$file" ] || [ -L "$file" ]; then cp -a -- "$file" .; fi
            done
            """.ReplaceLineEndings("\n"), "carry", from], ct);
        return true;
    }

    /// <summary>Takes back what <see cref="RegisterAsync"/> made: the checkout's folder with whatever is in it by now, its registration and its branch.</summary>
    public async Task ForgetAsync(CopyLease copy, CancellationToken ct)
    {
        if (await folders.StatAsync(copy.Path, ct) is { Identity: { } identity })
        {
            await folders.MoveAsideAsync(copy, ct);
            await folders.DeleteAsync(copy, identity, ct);
        }
        await trees.UnregisterAsync(copy, ct);
        await trees.UndoReservationAsync(copy with { Commit = tips[copy.Id] }, ct);
    }

    async Task<string> TextAsync(ILease lease, string file, CancellationToken ct) => Encoding.UTF8.GetString(await lease.ReadAsync(file, ct) ?? []).TrimEnd('\r', '\n');

    // These say which checkout it is. Everything else says how far the work in it had come.
    static readonly string[] Binding = ["HEAD", "gitdir", "commondir", "locked"];

    async Task BringAsync(ILease first, ILease second, string folder, CopyLease from, CopyLease to, CancellationToken ct)
    {
        foreach (var (path, entry) in await first.ListAsync(folder))
        {
            if (Binding.Contains(path) || entry.Link) continue;
            if (entry.Folder)
            {
                await second.CreateFolderAsync(path);
                await BringAsync(first, second, path, from, to, ct);
                continue;
            }
            var content = await first.ReadAsync(path, ct) ?? throw new IOException($"{path} is gone.");
            // A rebase notes the branch it will put on its result.
            if (path.EndsWith("/head-name", StringComparison.Ordinal) && from.Branch is { } was && Encoding.UTF8.GetString(content).TrimEnd() == Worktrees.Branch(was))
                content = Encoding.UTF8.GetBytes(Worktrees.Branch(to.Branch!) + "\n");
            await second.WriteWholeAsync(path, content, ct);
        }
    }
}
