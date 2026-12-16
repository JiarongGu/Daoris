using Daoris.Kernel;
using Daoris.Runtime.Protocol;

namespace Daoris.Records;

public sealed partial class RecordService
{
    public const string Name = "record";
    public static Service Member { get; } = new("records", [], [RuntimeProtocol.Act(Name)], []);
}
