using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Text.Json;
using Daoris.Runtime;

namespace Daoris.Driver.Acp;

/// <summary>The role's doors as an MCP server for one run. An ACP program starts each server as a stdio child, so the child only passes lines on
/// (<see cref="DoorLine"/>). The doors and the session stay in the parent. Several can be open at once: one that waits for a person holds no other back.</summary>
sealed class AcpDoors(RunStart start, string program, Action<string> close)
{
    readonly ImmutableSortedDictionary<string, string> names = WireNames.Of(start.Doors.Keys);
    readonly ConcurrentDictionary<ActId, TaskCompletionSource<McpResult>> pending = [];
    int turn, number;
    readonly TaskCompletionSource listed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public void Turn(int current) => Volatile.Write(ref turn, current);

    /// <summary>One that the program has given up is passed over.</summary>
    public void Result(ActId id, ActEnd end, string text)
    {
        if (pending.TryGetValue(id, out var call)) call.TrySetResult(DoorServer.Result(end, text));
    }

    public void End(int? number)
    {
        foreach (var id in pending.Keys)
            if (number is null || id.Turn == number) Result(id, ActEnd.Refused, "turn ended");
    }

    public Task Completion { get; private set; } = Task.CompletedTask;
    /// <summary>The program was told what tools there are.</summary>
    public Task Listed => listed.Task;

    /// <param name="reach">How the child reaches this side, made only where there are doors to reach.</param>
    public object[] Start(CancellationToken stop, Func<Report.ActProposed, Task> propose, Func<DoorLine> reach)
    {
        if (start.Doors.IsEmpty) return [];
        var line = reach();
        Completion = Serve(line, propose, stop);
        var (command, args) = line.Child;
        return [new { name = DoorServer.Name, command, args, env = line.Variables.Select(v => new { name = v.Key, value = v.Value }).ToArray() }];
    }

    async Task Serve(DoorLine child, Func<Report.ActProposed, Task> propose, CancellationToken stop)
    {
        using (child)
        try
        {
            var (says, told) = await child.OpenAsync(stop);
            await DoorServer.Of(start.Doors).ServeAsync(told, says, (name, arguments, ct) => Call(name, arguments, propose, ct), stop, () => listed.TrySetResult());
            var why = await child.WhyAsync(stop);
            if (!stop.IsCancellationRequested) close($"{program} MCP disconnected{(why.Length > 0 ? $": {why}" : "")}");
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        catch (Exception e) { Lost(e, stop); }
    }

    void Lost(Exception e, CancellationToken stop)
    {
        if (!stop.IsCancellationRequested) close($"{program} MCP: {e.Message}");
    }

    async Task<McpResult> Call(string name, JsonElement arguments, Func<Report.ActProposed, Task> propose, CancellationToken ct)
    {
        var door = names[name];
        var id = new ActId(start.Run, Volatile.Read(ref turn), $"mcp-{++number}");
        Report.ActProposed proposal;
        try { proposal = start.Doors[door].Propose(id, door, arguments); }
        catch (JsonException e) { return DoorServer.Result(ActEnd.Refused, e.Message); }
        var reply = pending[id] = new(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            // The run could not take the act, which is no answer for the model.
            try { await propose(proposal); }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                Lost(e, ct);
                throw;
            }
            return await reply.Task.WaitAsync(ct);
        }
        finally { pending.TryRemove(id, out _); }
    }
}
