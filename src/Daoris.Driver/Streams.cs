using System.Buffers;
using System.Text;
using System.Threading.Channels;
using Daoris.Hal.Protocol;
using Daoris.Runtime;

namespace Daoris.Driver;

public abstract partial class StreamRun
{
    static readonly TimeSpan Patience = TimeSpan.FromSeconds(2);
    readonly Channel<string> input = Channel.CreateUnbounded<string>();
    readonly Queue<string> tail = [];
    readonly TaskCompletionSource<string> closing = new(TaskCreationOptions.RunContinuationsAsynchronously);
    string? writeFailure;
    Task lifetime = Task.CompletedTask;

    // A check may wait on Hal while stdout can still report a failed opening or EOF.
    // Cancel it at close and include it in the bounded drain.
    protected Task OpeningCheck { get; set; } = Task.CompletedTask;

    bool Closing => closing.Task.IsCompleted;
    void Enqueue(string line) => input.Writer.TryWrite(line);

    protected void Send(string line)
    {
        if (capture?.Withhold(line) != true) Enqueue(line);
    }

    protected void Close(string reason)
    {
        lock (gate)
        {
            if (!closing.TrySetResult(reason)) return;
            input.Writer.TryComplete();
            Unsettled(reason);
        }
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
            stopping.Cancel();
            await Bounded(clock, Patience, _ => writes).ConfigureAwait(false);
            // Hal ends its input, gives it the grace of its start and kills what still runs. What it says until then is still read.
            await Bounded(clock, Grace.Whole + Patience, ct => machine.EndAsync(Tree, ct)).ConfigureAwait(false);
            using var waiting = new CancellationTokenSource();
            var ended = machine.EndedAsync(Tree, waiting.Token);
            await Bounded(clock, Patience, _ => ended).ConfigureAwait(false);
            if (ended.IsCompletedSuccessfully) exit = await ended.ConfigureAwait(false);
            else waiting.Cancel();
            await Bounded(clock, Patience, _ => Task.WhenAll(output, errors, OpeningCheck)).ConfigureAwait(false);
        }
        finally
        {
            stopping.Dispose();
            reading.Cancel();
            streams.Dispose();
            lock (gate)
            {
                ready = false;
                if (!cancelled && !refused)
                    sink.Report(new Report.RunEnded(reason, exit, [.. tail]) { ProtocolFailure = protocolFailure, Unsuited = unsuited });
            }
        }
        if (refused) throw new MarkRefusedException();
    }

    // The run's settlement proves the end. A close waits only so long for each step of its own, and goes on where one failed.
    static async Task Bounded(TimeProvider clock, TimeSpan span, Func<CancellationToken, Task> wait)
    {
        using var bound = new CancellationTokenSource(span, clock);
        try { await wait(bound.Token).WaitAsync(bound.Token).ConfigureAwait(false); }
        catch (Exception e) when (e is OperationCanceledException or InvalidOperationException or IOException or HalFault) { }
    }

    async Task WriteLines(Task output, CancellationToken ct)
    {
        try
        {
            await foreach (var line in input.Reader.ReadAllAsync(ct).ConfigureAwait(false))
            {
                lock (gate) capture?.Sending(line);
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
            await Bounded(clock, Patience, _ => Task.WhenAny(output, closing.Task)).ConfigureAwait(false);
            lock (gate) Route(null);
        }
    }

    // Only replies to outstanding calls can still matter during the bounded drain.
    protected virtual void Drain(string line) { }

    void Route(string? line, string? loss = null)
    {
        try
        {
            if (!Closing && !Expired()) Read(line, writeFailure ?? loss ?? "end of stream");
            else if (ready && line != null) Drain(line);
        }
        catch (Exception e) { Close(e.Message); }
    }

    protected static readonly UTF8Encoding Utf8 = new(false, true);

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
