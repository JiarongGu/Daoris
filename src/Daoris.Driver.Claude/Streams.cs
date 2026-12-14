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
        var writes = WriteLines(reading.Token);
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
                opened.TrySetResult();
            }
        }
    }

    internal static async Task Bounded(TimeProvider clock, Func<CancellationToken, Task> wait)
    {
        using var bound = new CancellationTokenSource(Grace, clock);
        try { await wait(bound.Token).WaitAsync(bound.Token).ConfigureAwait(false); }
        catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException or IOException or HalFault) { }
    }

    async Task WriteLines(CancellationToken ct)
    {
        try
        {
            await foreach (var line in input.Reader.ReadAllAsync(ct).ConfigureAwait(false))
            {
                await streams.Input.WriteAsync(Encoding.UTF8.GetBytes(line + "\n"), ct).ConfigureAwait(false);
                await streams.Input.FlushAsync(ct).ConfigureAwait(false);
            }
        }
        catch (Exception e) when (e is OperationCanceledException or IOException or ObjectDisposedException)
        {
            lock (gate) Lost(e.Message);
        }
    }

    async Task ReadLines(Stream stream, bool stdout, CancellationToken ct)
    {
        using var reader = new StreamReader(stream, new UTF8Encoding(false, stdout), false, leaveOpen: true);
        try
        {
            while (true)
            {
                var line = await reader.ReadLineAsync(ct).ConfigureAwait(false);
                lock (gate)
                {
                    if (line != null)
                    {
                        if (tail.Count == 16) tail.Dequeue();
                        tail.Enqueue(line);
                    }
                    if (stdout && !Closing) Read(line);
                }
                if (line == null) break;
            }
        }
        catch (Exception e) when (e is OperationCanceledException or IOException or ObjectDisposedException)
        {
            lock (gate) Lost(e.Message);
        }
        catch (DecoderFallbackException e)
        {
            lock (gate)
            {
                if (!Closing && ready) sink.Report(new Report.Malformed(e.Message));
                Close(e.Message);
            }
        }
    }
}
