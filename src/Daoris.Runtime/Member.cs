using Daoris.Kernel;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Runtime;

// Configuration tests compose the same charter without running the runtime.
public sealed partial class RuntimeService
{
    public static Service Member { get; } = new(Requests, Facts, Served, DirectNotices);
}
