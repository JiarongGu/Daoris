using Daoris.Kernel;
using Daoris.Runtime.Protocol;

namespace Daoris.Work;

// Tests of inner layers link only this declaration when composing the desktop charter.
public sealed partial class WorkService
{
    internal const string Opened = "task.opened@1", Claimed = "task.claimed@1", Noted = "task.noted@1",
        Changed = "task.status@1", Released = "task.released@1", Retry = "task.retry@1";

    public static Service Member { get; } = new("work", [Opened, Claimed, Noted, Changed, Released],
        [.. new[] { "open", "board", "claim", "status", "note" }.Select(RuntimeProtocol.Act)], [Retry]);
}
