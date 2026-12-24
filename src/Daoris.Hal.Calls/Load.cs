using System.Text.Json.Serialization;

namespace Daoris.Hal.Protocol;

/// <summary>The load of the machine, with what each group named uses, read at one moment. Processor times count from the system's start.</summary>
public sealed record MachineReading(long MemoryTotal, long MemoryAvailable, TimeSpan ProcessorBusy, TimeSpan ProcessorTime,
    int Processors, IReadOnlyDictionary<string, GroupUsage> Groups, TimeSpan SampledAt) : IDisposable
{
    public IReadOnlyList<ProgramReading> Programs { get; init; } = [];
    public void Dispose() { }
}

public sealed record ProgramReading(string Tree, int Pid, string Program, DateTimeOffset Started,
    string? End = null, int? Code = null, DateTimeOffset? Ended = null);

/// <summary>What the programs of a group use now and have used, those that ended included.</summary>
public sealed record GroupUsage(long Memory, long MemoryPeak, TimeSpan Processor, int Processes)
{
    /// <summary>Something that ran in it is missing from these figures, such as a program at a site. They are the least it can be.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Partial { get; init; }
}
