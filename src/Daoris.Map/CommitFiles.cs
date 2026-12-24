using Daoris.Configuration;
using Daoris.Hal.Protocol;
using Daoris.Kernel;
using Daoris.Repositories;

namespace Daoris.Map;

/// <summary>A registered repository as the analysis reads it: the commit its main line stands at, asked through Hal. A question is asked again while the record
/// or the file service is busy.</summary>
sealed class CommitFiles(RecordWrites writes, CommitReader git, Repository repo) : IProjectFiles
{
    public Task<string> VersionAsync(CancellationToken ct) => AskAsync(() => git.TipAsync(repo.Folder, repo.Line, ct), ct);

    public Task<IReadOnlyDictionary<string, string>> FilesAsync(string version, CancellationToken ct) =>
        AskAsync<IReadOnlyDictionary<string, string>>(async () => await git.FilesAsync(repo.Folder, version, ct), ct);

    // Many files are read at once. One read again after a pause asks only for those that have not come.
    public Task ReadAsync(IReadOnlyCollection<string> ids, Action<string, string?, string?> each, CancellationToken ct)
    {
        var left = ids.ToHashSet();
        return AskAsync(async () =>
        {
            await git.TextsAsync(repo.Folder, [.. left], (id, text, why) =>
            {
                left.Remove(id);
                each(id, text, why);
            }, ct);
            return left;
        }, ct);
    }

    async Task<T> AskAsync<T>(Func<Task<T>> ask, CancellationToken ct) where T : class
    {
        try
        {
            return (await writes.RetryAsync(async () =>
            {
                ct.ThrowIfCancellationRequested();
                try { return await ask(); }
                catch (HalFault e) when (e.Fault is Fault.Busy or Fault.TimedOut or Fault.Interrupted) { return null; }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new TimeoutException(); }
            }, ct, repeat: result => result is null))!;
        }
        catch (HalFault e) { throw new Unreadable($"File read failed ({e.Fault})."); }
        catch (TimeoutException) { throw new Unreadable("Git or the file service did not answer."); }
    }
}
