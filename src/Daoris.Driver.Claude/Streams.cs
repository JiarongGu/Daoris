using System.Buffers;
using System.Text;
using System.Threading.Channels;
using Daoris.Hal.Protocol;
using Daoris.Runtime;

namespace Daoris.Driver.Claude;

sealed partial class ClaudeRun
{
    static readonly TimeSpan Grace = TimeSpan.FromSeconds(2);
    readonly ProgramStreams streams = program.Streams ?? throw new InvalidOperationException("the program has no streams");
    readonly Channel<string> input = Channel.CreateUnbounded<string>();
    readonly Queue<string> tail = [];
    readonly TaskCompletionSource<string> closing = new(TaskCreationOptions.RunContinuationsAsynchronously);
    string? writeFailure;
    Task lifetime = Task.CompletedTask;

    bool Closing => closing.Task.IsCompleted;
    void Send(string line) => input.Writer.TryWrite(line);

    void Close(string reason)
    {
        if (closing.TrySetResult(reason)) input.Writer.TryComplete();
    }

    async Task Serve()
    {
        using var reading = new CancellationTokenSource();
        var errors = ReadLines(streams.Error, false, reading.Token);
        var output = ReadLines(streams.Output, true, reading.Token);
        var writes = WriteLines(output, reading.Token);
        var reason = await closing.Task.ConfigureAwait(false);
        int? exit = null;
        try
        {
            await Bounded(clock, _ => writes).ConfigureAwait(false);
            streams.Input.Dispose();
            await Bounded(clock, ct => machine.StopAsync(program.Tree, ct)).ConfigureAwait(false);
            using var waiting = new CancellationTokenSource();
            var ended = machine.EndedAsync(program.Tree, waiting.Token);
            await Bounded(clock, _ => ended).ConfigureAwait(false);
            if (!ended.IsCompletedSuccessfully)
            {
                await Bounded(clock, ct => machine.KillAsync(program.Tree, ct)).ConfigureAwait(false);
                await Bounded(clock, _ => ended).ConfigureAwait(false);
            }
            if (ended.IsCompletedSuccessfully) exit = await ended.ConfigureAwait(false);
            else waiting.Cancel();
            await Bounded(clock, _ => Task.WhenAll(output, errors)).ConfigureAwait(false);
        }
        finally
        {
            reading.Cancel();
            streams.Dispose();
            lock (gate)
            {
                if (!cancelled && !refused) sink.Report(new Report.RunEnded(reason, exit, [.. tail]));
            }
        }
        if (refused)
        {
            if (exit is null) throw new InvalidOperationException($"Claude could not resume ({reason}) and its tree's exit was not confirmed");
            throw new MarkRefusedException();
        }
    }

    internal static async Task Bounded(TimeProvider clock, Func<CancellationToken, Task> wait)
    {
        using var bound = new CancellationTokenSource(Grace, clock);
        try { await wait(bound.Token).WaitAsync(bound.Token).ConfigureAwait(false); }
        catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException or IOException or HalFault) { }
    }

    async Task WriteLines(Task output, CancellationToken ct)
    {
        try
        {
            await foreach (var line in input.Reader.ReadAllAsync(ct).ConfigureAwait(false))
            {
                if (capture != null) lock (gate) capture.Sending(line);
                await streams.Input.WriteAsync(Encoding.UTF8.GetBytes(line + "\n"), ct).ConfigureAwait(false);
                await streams.Input.FlushAsync(ct).ConfigureAwait(false);
            }
        }
        catch (Exception e)
        {
            lock (gate)
            {
                if (Closing) return;
                writeFailure = e.Message;
                input.Writer.TryComplete();
            }
            await Bounded(clock, _ => Task.WhenAny(output, closing.Task)).ConfigureAwait(false);
            lock (gate) Route(null);
        }
    }

    void Route(string? line, string? loss = null)
    {
        if (Closing) return;
        try { Read(line, loss); }
        catch (Exception e) { Close(e.Message); }
    }

    static readonly UTF8Encoding Utf8 = new(false, true);

    void Line(ReadOnlySpan<byte> bytes, bool stdout)
    {
        if (bytes is [.., (byte)'\r']) bytes = bytes[..^1];
        string line;
        try { line = Utf8.GetString(bytes); }
        catch (DecoderFallbackException) { line = "0x" + Convert.ToHexString(bytes); }
        lock (gate)
        {
            capture?.Received(line, stdout);
            if (tail.Count == 16) tail.Dequeue();
            tail.Enqueue(line);
            if (stdout) Route(line);
        }
    }

    async Task ReadLines(Stream stream, bool stdout, CancellationToken ct)
    {
        try
        {
            var buffer = new byte[4096];
            var line = new ArrayBufferWriter<byte>();
            while (await stream.ReadAsync(buffer, ct).ConfigureAwait(false) is > 0 and var count)
            {
                var rest = buffer.AsSpan(0, count);
                while (rest.IndexOf((byte)'\n') is >= 0 and var end)
                {
                    line.Write(rest[..end]);
                    Line(line.WrittenSpan, stdout);
                    line.ResetWrittenCount();
                    rest = rest[(end + 1)..];
                }
                line.Write(rest);
            }
            if (line.WrittenCount != 0) Line(line.WrittenSpan, stdout);
            if (stdout) lock (gate) Route(null);
        }
        catch (Exception e)
        {
            if (stdout) lock (gate) Route(null, e.Message);
        }
    }
}
