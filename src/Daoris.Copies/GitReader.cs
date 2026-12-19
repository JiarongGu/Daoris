using System.Threading.Channels;
using Daoris.Hal.Protocol;
using Daoris.Kernel;

namespace Daoris.Copies;

/// <summary>Serial commit reads for a service that owns its inbox. Forward exit
/// notices even before the start reply arrives. Closing releases the last wait.</summary>
public sealed class GitReader : IDisposable
{
    readonly Channel<Message> exits = Channel.CreateUnbounded<Message>();
    readonly Programs programs;
    readonly Worktrees trees;

    public GitReader(RecordWrites writes, ProgramEnvironment? handed)
    {
        programs = new(writes, handed, exits.Reader);
        trees = new(programs, writes);
    }

    public void Exited(Message message) => exits.Writer.TryWrite(message);
    public void Dispose() => exits.Writer.TryComplete();

    public Task<string> TipAsync(string folder, string line, CancellationToken ct) =>
        trees.ResolveAsync(folder, line, null, ct);

    public async Task<Dictionary<string, string>> FilesAsync(string folder, string commit, CancellationToken ct)
    {
        var files = new Dictionary<string, string>();
        await programs.ListAsync(folder, commit, entry =>
        {
            var tab = entry.IndexOf('\t');
            if (tab < 0 || entry[..tab].Split(' ') is not [_, var type, var id] ||
                id.Length != commit.Length || !id.All(char.IsAsciiHexDigit))
                throw new InvalidDataException("Invalid Git tree entry.");
            if (type == "blob") files.Add(entry[(tab + 1)..], id);
        }, ct);
        return files;
    }

    public async Task<string> TextAsync(string folder, string blob, CancellationToken ct) =>
        (await programs.Git(folder, ct, "cat-file", "blob", blob)).TrimStart('\uFEFF');
}
