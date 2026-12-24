using Daoris.Hal.Protocol;

namespace Daoris.Repositories;

/// <summary>A tree is built in an index of Daoris's own, kept in the repository for that moment, so the one the person or an agent stages in is never touched.
/// It goes with its lock when the work leaves. What a stop left behind is known by its name.</summary>
static class PrivateIndex
{
    const string Prefix = "daoris-index-", Lock = ".lock";

    internal static async Task<T> UseAsync<T>(GitPrograms git, string folder, string registration, Func<Func<string[], Task<string>>, Task<T>> build, CancellationToken ct)
    {
        var index = $"{registration}/{Prefix}{Guid.NewGuid():N}";
        try { return await build(args => git.WithIndexAsync(folder, index, ct, args)); }
        finally { foreach (var left in new[] { index, index + Lock }) (await git.Hal.DeleteAsync(left, git.Deadline)).Check(); }
    }

    // Only for a caller whose own saves take turns: another's could still be at work.
    internal static async Task ClearAsync(GitPrograms git, string registration, CancellationToken ct)
    {
        using var folder = (await git.Hal.OpenLeaseAsync(registration, git.Deadline, cancel: ct)).Required();
        foreach (var (name, entry) in await folder.ListAsync())
        {
            if (entry.Folder || entry.Link || !name.StartsWith(Prefix, StringComparison.Ordinal)) continue;
            var id = name[Prefix.Length..];
            if (id.EndsWith(Lock, StringComparison.Ordinal)) id = id[..^Lock.Length];
            if (Guid.TryParseExact(id, "N", out _)) (await git.Hal.DeleteAsync($"{registration}/{name}", git.Deadline, cancel: ct)).Check();
        }
    }
}
