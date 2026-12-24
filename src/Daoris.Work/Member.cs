using Daoris.Kernel;
using Daoris.Runtime.Protocol;

namespace Daoris.Work;

// Tests of inner layers link only this declaration when composing the desktop charter.
public sealed partial class Team
{
    /// <summary>A call of Work's own is due to be tried again.</summary>
    internal const string Due = "work.due@1";
    /// <summary>The room a plain reading took for its reader, apart from the writer's.</summary>
    internal const string ReadRoom = "task.readRoom@1";

    public static Service Member { get; } = new(WorkProtocol.Name, [.. WorkProtocol.Facts, ReadRoom], [.. WorkProtocol.Doors.Select(RuntimeProtocol.Act)], [Due]);
}
