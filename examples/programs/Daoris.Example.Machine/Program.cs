using Daoris.Admission;
using Daoris.Hal;
using Daoris.Hal.Protocol;
using Daoris.Hal.Windows;

var platform = new WindowsPlatform();
if (platform.Enter(args) is { } entered) return entered;
if (args is ["check", var size])
{
    // What stands in for a project's checks: it takes its memory, works for a moment and is done.
    var held = new byte[int.Parse(size) << 20];
    for (var until = DateTime.UtcNow.AddMilliseconds(600); DateTime.UtcNow < until;) Random.Shared.NextBytes(held.AsSpan(0, 1 << 16));
    return held.Length > 0 ? 0 : 1;
}

// As if this were all the computer had to spare, so that something has to wait on any computer.
const long Spare = 600L << 20;
var clock = TimeProvider.System;
var began = clock.GetTimestamp();
var groups = new Dictionary<string, IGroup>();
var scheduler = new Scheduler((names, _) => Task.FromResult<MachineReading?>(Read(names)), clock, bound: TimeSpan.FromSeconds(10),
    args is [var file] ? new CostText(Path.GetFullPath(file)) : null);
var deciding = scheduler.RunAsync();

// Two projects call their checks the same. One needs ten times the memory of the other.
foreach (var round in new[] { "Nobody knows yet what the checks cost", "Each project's checks are known" })
{
    Console.WriteLine($"\n{round}:");
    await Task.WhenAll(CheckAsync("shop", 200), CheckAsync("notes", 20), CheckAsync("notes", 20));
}
scheduler.Stop();
await deciding;
return 0;

async Task CheckAsync(string project, int size)
{
    using var place = scheduler.Ask(new(Demand.ProgramKind, "check", project, Session: $"an agent in {project}", Span: TimeSpan.FromMinutes(1)));
    await place.FirstLook;
    if (place.Wait is { } wait) Say($"{project} waits for {wait.Reading}: it needs {Told(wait.Need)}, there is {Told(wait.Available)}");
    var grant = await place.Granted;

    var name = Guid.NewGuid().ToString("N");
    await using var group = platform.Processes.OpenGroup();
    lock (groups) groups[name] = group;
    place.Track(name);
    Say($"{project} starts{(grant.Squeezed ? ", though there is little room" : "")}");
    var started = clock.GetTimestamp();
    var result = group.Start(new(Environment.ProcessPath!, ["check", $"{size}"], platform.Processes.RequiredEnvironment, platform.Paths.FromSystem(AppContext.BaseDirectory)));
    if (result is not StartResult.Started { Tree: var tree }) throw new InvalidOperationException(result.ToString());
    var output = Task.WhenAll(tree.Output.CopyToAsync(Stream.Null), tree.Error.CopyToAsync(Console.OpenStandardError()));
    var exit = await tree.Exited;
    var took = clock.GetElapsedTime(started);
    await output;
    await group.DisposeAsync();
    place.Finished(name);
    lock (groups) groups.Remove(name);

    // Only work that went well says what it takes.
    if (exit is not { Kind: ExitKind.Finished, Code: 0 } || Cost.Of([Used(group)], took) is not { } cost) { Say($"{project} failed: {exit}"); return; }
    place.Learn("check", cost);
    Say($"{project} is done. It took {Told(cost.Memory)} and {cost.Processors:0.0} processors");
}

// The scheduler asks for the groups it gave a place to. A host that has the bus gets the same reading from Hal.
MachineReading Read(string[] names)
{
    Dictionary<string, GroupUsage> live;
    lock (groups) live = names.Where(groups.ContainsKey).ToDictionary(name => name, name => Used(groups[name]));
    var now = platform.Load.Machine();
    var left = Math.Min(now.MemoryAvailable, Math.Max(0, Spare - live.Values.Sum(g => g.Memory)));
    return new(now.MemoryTotal, left, now.ProcessorBusy, now.ProcessorTime, now.Processors, live, clock.GetElapsedTime(began));
}

static GroupUsage Used(IGroup group)
{
    var usage = group.Measure();
    return new(usage.Memory, usage.MemoryPeak, usage.Processor, usage.Processes) { Partial = usage.Partial };
}

void Say(string what) => Console.WriteLine($"  {clock.GetElapsedTime(began).TotalSeconds,5:0.0} s  {what}");
static string Told(double bytes) => $"{bytes / (1 << 20):0} MiB";

/// <summary>The costs in a file of the host's choosing, so that the next start knows them.</summary>
sealed class CostText(string path) : ICostStore
{
    public async Task<byte[]?> ReadAsync(CancellationToken until) => File.Exists(path) ? await File.ReadAllBytesAsync(path, until) : null;
    public Task WriteAsync(ReadOnlyMemory<byte> costs, CancellationToken until) => File.WriteAllBytesAsync(path, costs, until);
}
