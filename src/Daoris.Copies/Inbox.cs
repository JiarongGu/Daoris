using Daoris.Kernel;

namespace Daoris.Copies;

/// <summary>The service's one reader. While a program runs, the next request for the group can arrive among the messages sent to this handle alone.
/// It waits here for its turn.</summary>
sealed class Inbox(RecordWrites writes)
{
    readonly Queue<Read> waiting = new();

    // Its time was running while it waited. It has all of it from its turn on.
    public async Task<Read?> NextAsync()
    {
        if (!waiting.TryDequeue(out var next)) return await writes.Handle.ReadAsync();
        await writes.RetryAsync(() => writes.Handle.Renew(next.Receipt));
        return next;
    }

    /// <summary>The next message sent to this handle alone.</summary>
    public async Task<Message> ToldAsync(CancellationToken ct)
    {
        while (true)
        {
            var read = await writes.Handle.ReadAsync(ct) ?? throw new OperationCanceledException(ct);
            if (read.Group is not null) { waiting.Enqueue(read); continue; }
            await NoticeAsync(read);
            return read.Message.Message;
        }
    }

    public Task NoticeAsync(Read read)
    {
        read.Attachment?.Dispose();
        var answer = read.Request ? new Message(CopiesService.Refused, read.Message.Message.Subject) { Text = "Send a broadcast to Copies" } : null;
        return writes.RetryAsync(() => writes.Handle.Acknowledge(read.Receipt, answer));
    }
}
