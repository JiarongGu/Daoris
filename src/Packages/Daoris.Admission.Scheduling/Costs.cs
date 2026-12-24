using System.Text.Json;
using Daoris.Hal.Protocol;

namespace Daoris.Admission;

public sealed record Cost(long Memory, double Processors)
{
    /// <summary>What ended work took: the peaks of its groups together, and the processors they kept busy on average. None where a group was not read,
    /// was read only in part, or took nothing. Such a figure would let the next one start against too little.</summary>
    public static Cost? Of(IEnumerable<GroupUsage?> ended, TimeSpan wall)
    {
        long memory = 0;
        var processor = TimeSpan.Zero;
        foreach (var group in ended)
        {
            if (group is null or { Partial: true }) return null;
            memory += group.MemoryPeak;
            processor += group.Processor;
        }
        return wall > TimeSpan.Zero && (memory > 0 || processor > TimeSpan.Zero) ? new(memory, processor / wall) : null;
    }
}

/// <summary>What the machine and the groups on it did between two readings.</summary>
public readonly record struct LoadSpan(MachineReading From, MachineReading To)
{
    TimeSpan Counted => To.ProcessorTime - From.ProcessorTime;
    public bool Advanced => Counted > TimeSpan.Zero;

    /// <summary>The processors nobody used, on average.</summary>
    public double Idle => Advanced ? To.Processors * Math.Clamp(1 - (To.ProcessorBusy - From.ProcessorBusy) / Counted, 0, 1) : To.Processors;

    /// <summary>The processors a group kept busy, on average. One opened in between counts from nothing.</summary>
    public double Processors(string group) => Advanced && To.Groups.TryGetValue(group, out var now)
        ? (now.Processor - (From.Groups.GetValueOrDefault(group)?.Processor ?? default)) / Counted * To.Processors : 0;
}

/// <summary>Where a host keeps what work cost. It is one small text, whole at every write. Nothing is written before a read has succeeded.</summary>
public interface ICostStore
{
    /// <summary>What was last written, or none. Asked again after it failed.</summary>
    Task<byte[]?> ReadAsync(CancellationToken until);
    Task WriteAsync(ReadOnlyMemory<byte> costs, CancellationToken until);
}

/// <summary>What the same work took the last times, for each repository it ran in.</summary>
sealed class Costs(ICostStore? store)
{
    const int Kept = 3;
    sealed record Sample(string Repository, long Memory, double Processors);
    Dictionary<string, Sample[]> history = [];

    /// <summary>Whether what was kept before has been read. Until then there is only what was learned since, and nothing is written over the rest.</summary>
    public bool Opened { get; private set; } = store is null;
    public bool Any => history.Count > 0;

    /// <summary>Read what was kept, and put what was learned while it could not be read after it.</summary>
    public async Task OpenAsync(CancellationToken until)
    {
        if (Opened) return;
        var bytes = await store!.ReadAsync(until).ConfigureAwait(false);
        var since = history;
        // Costs are learned again. Text nobody can read must not keep every piece of work from starting.
        try { if (bytes is not null) history = JsonSerializer.Deserialize<Dictionary<string, Sample[]>>(bytes) ?? []; }
        catch (JsonException error) { Scheduler.Report(error); }
        Opened = true;
        if (since == history) return;
        foreach (var (name, samples) in since)
            foreach (var sample in samples) Learn(name, sample);
    }

    /// <summary>A tenth over the most it took here. Until it has run here, what the asker expects, then what work of that name took elsewhere.</summary>
    public Cost Estimate(Demand ask)
    {
        var known = history.GetValueOrDefault(Name(ask)) ?? [];
        Sample[] recent = [.. known.Where(s => s.Repository == ask.Repository)];
        if (recent.Length == 0 && ask.Estimate is { } expected) return expected;
        if (recent.Length == 0) recent = [.. known.TakeLast(Kept)];
        if (recent.Length == 0) return ask.Kind == Demand.SessionKind ? new(512L << 20, 0.5) : new(1L << 30, 1);
        return new((long)Math.Ceiling(recent.Max(c => c.Memory) * 1.1m), recent.Max(c => c.Processors) * 1.1);
    }

    public void Learn(Demand ask, Cost took) => Learn(Name(ask), new(ask.Repository, took.Memory, took.Processors));

    void Learn(string name, Sample took)
    {
        var known = history.GetValueOrDefault(name) ?? [];
        var over = known.Count(s => s.Repository == took.Repository) - (Kept - 1);
        history[name] = [.. known.Where(s => s.Repository != took.Repository || --over < 0), took];
    }

    public Task SaveAsync(CancellationToken until) =>
        store?.WriteAsync(JsonSerializer.SerializeToUtf8Bytes(history), until) ?? Task.CompletedTask;

    static string Name(Demand ask) => $"{ask.Kind}/{ask.Key}";
}
