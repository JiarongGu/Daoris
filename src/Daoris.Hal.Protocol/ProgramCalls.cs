using System.Text;
using Daoris.Kernel;

namespace Daoris.Hal.Protocol;

/// <summary>What a program is given on its input, and how much of what it says is taken. With an <see cref="Entry"/> its output is read as NUL-delimited
/// entries, with a <see cref="Chunk"/> as the bytes come, and otherwise whole. Past a limit the call fails: part of an answer is never passed off as all.
/// Who takes the bytes as they come has them also of a program that is stopped.</summary>
public sealed record ProgramPipes
{
    public ReadOnlyMemory<byte> Input { get; init; }
    public Action<string>? Entry { get; init; }
    public Action<ReadOnlyMemory<byte>>? Chunk { get; init; }
    public Action<ReadOnlyMemory<byte>>? ErrorChunk { get; init; }
    public int? Most { get; init; }
    public int? MostError { get; init; }
}

public sealed record ProgramSaid(int Code, string Output, string Error);

/// <summary>Runs a program from its start to its end, one at a time, for a service that waits on it: both pipes are read together, and only Hal's word proves
/// the end. <paramref name="told"/> gives the next message sent to this handle alone, read in the service's own way, since a handle has one reader.</summary>
public sealed class ProgramCalls(RecordWrites writes, Func<CancellationToken, Task<Message>> told)
{
    public HalClient Hal { get; } = new(writes.Handle);
    public DateTimeOffset Deadline => writes.Deadline;
    public TimeProvider Clock => writes.Clock;

    /// <param name="site">Where it runs, with its folder, arguments and variables in that system's spelling (<see cref="HalClient.StartAsync"/>).</param>
    public async Task<ProgramSaid> RunAsync(string program, IReadOnlyList<string> arguments, string folder,
        IReadOnlyDictionary<string, string> environment, ProgramPipes pipes, CancellationToken ct, string? site = null)
    {
        // Once sent, collect the start even if the caller withdraws. Disposing the streams lets
        // the program go, and it gets to put away what it holds. Only the exit notice proves its end.
        ct.ThrowIfCancellationRequested();
        using var settlement = new CancellationTokenSource(writes.Lease, writes.Clock);
        var start = (await Hal.StartAsync(program, arguments, folder, environment, ProgramGrace.WhenAsked, writes.Deadline,
            cancel: settlement.Token, site: site).ConfigureAwait(false)).Required();
        using var streams = start.Streams!;
        using var stop = ct.Register(streams.Dispose);
        using var expired = settlement.Token.Register(streams.Dispose);
        async Task Supply()
        {
            try { if (!pipes.Input.IsEmpty) await streams.Input.WriteAsync(pipes.Input, ct).ConfigureAwait(false); }
            finally { streams.Input.Close(); }
        }
        var output = DrainAsync(streams.Output, ct, pipes.Most, pipes.Entry, pipes.Chunk);
        var error = DrainAsync(streams.Error, ct, pipes.MostError, chunk: pipes.ErrorChunk);
        var exit = ExitAsync(start.Tree, settlement.Token);
        // A pipe let go in the middle of a read or a write fails in its own words. The caller withdrew, and that is what it hears.
        try { await Task.WhenAll(output, error, exit, Supply()).ConfigureAwait(false); }
        catch (Exception) when (ct.IsCancellationRequested) { }
        ct.ThrowIfCancellationRequested();
        return new(await exit.ConfigureAwait(false), await output.ConfigureAwait(false), await error.ConfigureAwait(false));
    }

    async Task<int> ExitAsync(string tree, CancellationToken ct)
    {
        while (true)
        {
            var message = await told(ct).ConfigureAwait(false);
            if (message.Kind == HalProtocol.ProcEnded && message.Subject == tree &&
                message.Attrs[HalProtocol.AttrNames.For] == Value.Of(writes.Handle.Consumer) &&
                message.Attrs[HalProtocol.AttrNames.Code] is Value.Number code) return (int)code.V;
        }
    }

    const int LongestEntry = 65536;

    // Finish the pipe even after a bad entry so the program can report its exit.
    static async Task<string> DrainAsync(Stream stream, CancellationToken ct, int? limit, Action<string>? entry = null,
        Action<ReadOnlyMemory<byte>>? chunk = null)
    {
        if (limit is null && entry is null && chunk is null)
        {
            using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
            return await reader.ReadToEndAsync(ct).ConfigureAwait(false);
        }
        var remaining = limit is { } most ? (long)most : long.MaxValue;
        using var data = new MemoryStream();
        var utf8 = new UTF8Encoding(false, true);
        string Text() => utf8.GetString(data.GetBuffer(), 0, (int)data.Length);
        var buffer = new byte[8192];
        try
        {
            while (await stream.ReadAsync(buffer, ct).ConfigureAwait(false) is > 0 and var count)
            {
                remaining -= count;
                if (remaining < 0) throw new InvalidDataException("The program's output exceeded the size limit.");
                if (chunk is not null) { chunk(buffer.AsMemory(0, count)); continue; }
                int from = 0;
                while (entry is not null && Array.IndexOf(buffer, (byte)0, from, count - from) is >= 0 and var end)
                {
                    if (data.Length + end - from > LongestEntry) throw new InvalidDataException("An entry the program listed exceeded the size limit.");
                    data.Write(buffer, from, end - from);
                    entry(Text());
                    data.SetLength(0);
                    from = end + 1;
                }
                data.Write(buffer, from, count - from);
                if (entry is not null && data.Length > LongestEntry) throw new InvalidDataException("An entry the program listed exceeded the size limit.");
            }
            if (entry is not null && data.Length != 0) throw new InvalidDataException("The program's last entry is incomplete.");
            return Text();
        }
        catch (Exception e) when (e is InvalidDataException or ArgumentException)
        {
            await stream.CopyToAsync(Stream.Null, ct).ConfigureAwait(false);
            throw;
        }
    }
}
