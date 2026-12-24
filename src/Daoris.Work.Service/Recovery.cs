using Daoris.Copies;
using Daoris.Kernel;
using static Daoris.Runtime.Protocol.RuntimeProtocol;
using static Daoris.Work.Team;
using static Daoris.Work.WorkProtocol;

namespace Daoris.Work;

public sealed partial class WorkService
{
    // A lost claim receipt cannot authorize a new take or start. Only rejoin
    // one the same Work consumer actually sent before losing that receipt.
    readonly Dictionary<string, (string Kind, long? Sender, Message? Sent)> attempts = [];

    void Track(Dispatch? before, Dispatch after, long? sender)
    {
        if (before?.Owed == after.Owed) return;
        if (before?.Owed is [{ Staffing: true } prior]) attempts.Remove(prior.Key);
        if (after.Owed is [{ Kind: CopiesService.Take or Start } call])
            attempts[call.Key] = (call.Kind, sender, null);
    }

    async Task RecoverAsync(BoardItem task)
    {
        // New obligations belong to the live watch, behind any queued Stop.
        var owed = Job(task).Owed;
        await SettleAsync(task.Id);
        foreach (var call in owed)
            await DispatchAsync(task.Id, call.Id, replay: true);
    }

    static async Task<Outcome> RejoinAsync(string id, Call call, Task<Answer> waiting)
    {
        var answer = await waiting;
        answer.Attachment?.Dispose();
        return new(id, call.Id, answer.Reply?.Message, answer.Reason ?? answer.Word, answer.Seq);
    }
}
