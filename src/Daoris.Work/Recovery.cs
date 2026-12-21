using Daoris.Kernel;

namespace Daoris.Work;

public sealed partial class WorkService
{
    // A lost claim receipt cannot authorize a new take or start. Only rejoin
    // one the same Work consumer actually sent before losing that receipt.
    readonly Dictionary<string, (string Task, long? Sender)> attempts = [];
    readonly Dictionary<string, Message> interrupted = [];

    void Track(Message change, long? sender)
    {
        var task = board[change.Subject];
        if (change.Kind is Claimed or Released or Returning or Copied or Retrying or Made or Enrolled)
            interrupted.Remove(task.Id);
        if (task.Status == "staffing" && change.Kind is Staffing or Copied or Retrying or Made or Enrolled)
            attempts[dispatch[task.Id].Owed.Single().Key] = (task.Id, sender);
    }

    void Remember(Stored row)
    {
        if (row.Message.Key is { } key && attempts.TryGetValue(key, out var attempt) && row.From == attempt.Sender
            && dispatch[attempt.Task].Owed.Any(c => c.Key == key && c.Kind == row.Message.Kind))
            interrupted[attempt.Task] = row.Message;
    }

    async Task RecoverAsync(BoardItem task)
    {
        // New obligations belong to the live watch, behind any queued Stop.
        var owed = dispatch[task.Id].Owed;
        await SettleAsync(task.Id);
        foreach (var call in owed)
            await DispatchAsync(task.Id, call.Id, replay: true);
        interrupted.Remove(task.Id);
    }

    static async Task<Outcome> RejoinAsync(string id, Call call, Task<Answer> waiting)
    {
        var answer = await waiting;
        answer.Attachment?.Dispose();
        return new(id, call.Id, answer.Reply?.Message, answer.Reason ?? answer.Word, answer.Seq);
    }
}
