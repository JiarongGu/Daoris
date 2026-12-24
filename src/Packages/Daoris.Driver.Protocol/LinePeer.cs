using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;

namespace Daoris.Driver;

/// <summary>One side of a talk in which each line holds one JSON value and an answer carries the number of what it answers. What the lines hold is the
/// protocol's that derives from this. Kept here for all of them: lines never mix, a call given up leaves the other side to the rest, and every call hears
/// of a side that stopped. The streams are the caller's, and so is the program behind them if there is one. Closing this ends neither.</summary>
/// <param name="to">What the other side reads.</param>
/// <param name="from">What it writes.</param>
public abstract class LinePeer(Stream to, Stream from) : IAsyncDisposable
{
    readonly ConcurrentDictionary<long, TaskCompletionSource<JsonElement>> waiting = [];
    readonly SemaphoreSlim writing = new(1);
    readonly CancellationTokenSource closing = new();
    volatile string? over;
    Exception? broke;
    long last;

    /// <summary>Cancelled once this is closed, for what the other side is told beside the calls.</summary>
    protected CancellationToken Closing => closing.Token;

    /// <summary>One line the other side wrote, one after another. An answer goes to <see cref="Answer"/> or <see cref="Refuse"/>. A throw ends the talk.</summary>
    protected abstract void Read(JsonElement line);

    /// <summary>Send a line under a number of its own and wait for the answer to it.</summary>
    /// <param name="givenUp">What tells the other side that nobody waits for that number any more.</param>
    protected async Task<JsonElement> AskAsync(Func<long, object> line, Func<long, object> givenUp, CancellationToken ct)
    {
        var id = Interlocked.Increment(ref last);
        var answer = waiting[id] = new(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            if (over is { } why) throw new IOException(why);
            await SendAsync(line(id), ct).ConfigureAwait(false);
            return await answer.Task.WaitAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // It goes on serving the other calls.
            _ = SendAsync(givenUp(id), closing.Token);
            throw;
        }
        finally { waiting.TryRemove(id, out _); }
    }

    /// <summary>The answer to a number. One that nobody waits for is passed over.</summary>
    protected void Answer(long id, JsonElement answer)
    {
        if (waiting.TryRemove(id, out var asked)) asked.TrySetResult(answer);
    }

    /// <summary>The other side will not do what it was asked under this number. The talk goes on.</summary>
    protected void Refuse(long id, Exception why)
    {
        if (waiting.TryRemove(id, out var asked)) asked.TrySetException(why);
    }

    // A caller may leave while its line is still being written. The line is finished all the same, or the next one would begin inside it.
    protected async Task SendAsync(object line, CancellationToken ct)
    {
        try
        {
            var send = WriteAsync([.. JsonSerializer.SerializeToUtf8Bytes(line), (byte)'\n']);
            await send.WaitAsync(Closing).WaitAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (Closing.IsCancellationRequested && !ct.IsCancellationRequested)
        {
            throw new IOException(over ?? "It was closed.");
        }
    }

    async Task WriteAsync(byte[] line)
    {
        await writing.WaitAsync(Closing).ConfigureAwait(false);
        try
        {
            await to.WriteAsync(line, Closing).ConfigureAwait(false);
            await to.FlushAsync(Closing).ConfigureAwait(false);
        }
        catch (ObjectDisposedException e) { throw new IOException("Its input is closed.", e); }
        finally { writing.Release(); }
    }

    /// <summary>Read until the other side stops or this is closed. Every call still waiting then hears why.</summary>
    /// <returns>What broke the talk off, none where the other side ended it or this was closed.</returns>
    protected async Task<Exception?> ReadAsync()
    {
        var why = "It closed its output.";
        Exception? ended = null;
        try
        {
            using var reader = new StreamReader(from, new UTF8Encoding(false), leaveOpen: true);
            // The input of a console waits on, whatever its token says.
            while (await reader.ReadLineAsync(closing.Token).AsTask().WaitAsync(closing.Token).ConfigureAwait(false) is { } text)
            {
                JsonElement line;
                try { line = JsonElement.Parse(text); }
                catch (JsonException) { continue; }   // A line of its log, which belongs on its error stream.
                Read(line);
            }
        }
        catch (OperationCanceledException)
        {
            ended = broke;
            why = ended?.Message ?? "It was closed.";
        }
        catch (Exception e) { why = (ended = e).Message; }
        over = why;
        closing.Cancel();
        foreach (var asked in waiting.Values) asked.TrySetException(new IOException(why));
        return ended;
    }

    /// <summary>End the talk for a reason of this side's own, such as a line that could not be written.</summary>
    protected void Break(Exception why)
    {
        Interlocked.CompareExchange(ref broke, why, null);
        closing.Cancel();
    }

    public ValueTask DisposeAsync()
    {
        closing.Cancel();
        return ValueTask.CompletedTask;
    }
}
