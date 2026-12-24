using Daoris.Kernel;

namespace Daoris.Copies;

/// <summary>The service's one reader. While a program runs, the next request for the group can arrive among the messages sent to this handle alone.
/// It waits here for its turn.</summary>
sealed class Inbox(RecordWrites writes)
{
    readonly Queue<Read> waiting = new();

    public Task<Read?> NextAsync() => waiting.TryDequeue(out var next) ? Task.FromResult<Read?>(next) : writes.Handle.ReadAsync();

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
