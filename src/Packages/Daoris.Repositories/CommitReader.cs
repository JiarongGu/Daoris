using System.Text;
using System.Threading.Channels;
using Daoris.Hal.Protocol;
using Daoris.Kernel;

namespace Daoris.Repositories;

/// <summary>The commits of main checkouts, one read at a time, and what may have moved them, for a service that owns its inbox. Forward each message sent to
/// its handle alone, even before a read has begun. Closing releases the last wait.</summary>
public sealed class CommitReader : IAsyncDisposable
{
    // The entry of a submodule, whose commit is another repository's.
    const string Module = "160000";
    const int Longest = 4 << 20;
    static readonly UTF8Encoding Strict = new(false, true);
    readonly Channel<Message> told = Channel.CreateUnbounded<Message>();
    readonly RepositoryCalls repositories;

    public CommitReader(RecordWrites writes, ProgramEnvironment? handed)
    {
        var programs = new ProgramCalls(writes, ct => told.Reader.ReadAsync(ct).AsTask());
        repositories = new(new(programs, handed, most: 64 << 10));
        Lines = new(programs.Hal, writes);
    }

    /// <summary>The lines this service follows. Each tip read here also says which `.git` stands there now.</summary>
    public LineWatches Lines { get; }

    public void Told(Message message) => told.Writer.TryWrite(message);

    public ValueTask DisposeAsync()
    {
        told.Writer.TryComplete();
        return Lines.DisposeAsync();
    }

    public async Task<string> TipAsync(string folder, string branch, CancellationToken ct)
    {
        Lines.Met(folder, await repositories.MainAsync(folder, ct));
        return await repositories.TipAsync(folder, branch, ct);
    }

    public async Task<Dictionary<string, string>> FilesAsync(string folder, string commit, CancellationToken ct)
    {
        var files = new Dictionary<string, string>();
        foreach (var (path, mode, id) in await repositories.FilesAsync(folder, commit, 1 << 19, ct)
            ?? throw new InvalidDataException("The commit holds more files than the scan limit."))
            if (mode != Module) files.Add(path, id);
        return files;
    }

    /// <summary>The text of each of these blobs, one after another as they come, or why there is none.</summary>
    public Task TextsAsync(string folder, IEnumerable<string> blobs, Action<string, string?, string?> each, CancellationToken ct) =>
        repositories.BlobsAsync(folder, blobs, Longest, (id, content, missing) =>
        {
            if (content is null) each(id, null, missing ?? "The file exceeds the scan size limit.");
            else
            {
                string text;
                try { text = Strict.GetString(content).TrimStart('\uFEFF'); }
                catch (DecoderFallbackException e) { each(id, null, e.Message); return; }
                each(id, text, null);
            }
        }, ct);

    /// <summary>After a batch of reads.</summary>
    public void Release() => repositories.Release();
}
