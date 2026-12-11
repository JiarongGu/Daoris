using System.Collections.Concurrent;
using System.Diagnostics;
using Daoris.Hal.Protocol;
using Daoris.Kernel;
using static Daoris.Hal.Service.Attributes;

namespace Daoris.Hal.Service;

/// <summary>The groups the Hal service opened and the programs it started, by name, and the acts on them (`38-hal-service.md`, section 6). Each is held
/// under its opener or starter, whose end ends it.</summary>
sealed class Programs(Seat seat, IProcesses processes)
{
    readonly ConcurrentDictionary<string, Held> table = new(StringComparer.Ordinal);
    volatile bool stopping;

    sealed record Held(long Owner, IAsyncDisposable Thing);

    public static bool Within(string name, string around) => name == around || name.StartsWith(around + "/", StringComparison.Ordinal);

    public static object[] Reach(Message m) =>
        m.Attrs[m.Kind switch { HalProtocol.OpenGroup => HalProtocol.In, HalProtocol.StopTree or HalProtocol.KillTree => HalProtocol.Tree, _ => HalProtocol.Group }]
            is Value.Text name ? [name.V] : [];

    /// <summary>The principal the kernel says ended (a row it wrote, of kind `kernel.ended`, carrying `principal`), or none.</summary>
    public static long? EndOf(Stored row) =>
        row.From is null && row.Message.Kind == Kinds.Ended && row.Message.Attrs["principal"] is Value.Number id ? (long)id.V : null;

    public async Task<Reply> Act(Taken taken, long asker)
    {
        var (m, seq) = (taken.Request.Message, taken.Request.Seq);
        try
        {
            switch (m.Kind)
            {
                case HalProtocol.OpenGroup: return await Open(m, seq, asker).ConfigureAwait(false);
                case HalProtocol.CapGroup:
                    var caps = CapsOf(m);
                    return new(null, HalProtocol.ToBody(Answered(Named<IGroup>(m, HalProtocol.Group).Cap(caps))));
                case HalProtocol.StopGroup: Named<IGroup>(m, HalProtocol.Group).RequestStop(); break;
                case HalProtocol.KillGroup: Named<IGroup>(m, HalProtocol.Group).Kill(); break;
                case HalProtocol.EndGroup:
                    var ending = Named<IGroup>(m, HalProtocol.Group);
                    table.TryRemove(Text(m, HalProtocol.Group)!, out _);
                    await ending.DisposeAsync().ConfigureAwait(false);
                    break;
                case HalProtocol.Start: return Start(m, seq, asker);
                case HalProtocol.StopTree: Named<ITree>(m, HalProtocol.Tree).RequestStop(); break;
                case HalProtocol.KillTree: Named<ITree>(m, HalProtocol.Tree).Kill(); break;
                case HalProtocol.Environment: return new(null, HalProtocol.ToBody(processes.RequiredEnvironment));
                default: throw new UnreachableException($"{m.Kind} passed the service's kinds");
            }
            return new(null, "");
        }
        catch (KeyNotFoundException e) { return Reply.Failed(FileFaultKind.NotFound, e.Message); }
        catch (ArgumentException e) { return Reply.Failed(FileFaultKind.BadName, e.Message); }
        catch (ObjectDisposedException e) { return Reply.Failed(StartFailure.GroupEnded, e.Message); }
        catch (Exception e) { return Reply.Failed(FileFaultKind.Other, e.Message); }
    }

    async Task<Reply> Open(Message m, long seq, long asker)
    {
        var within = Text(m, HalProtocol.In);
        var (caps, tell) = (CapsOf(m), Text(m, HalProtocol.Tell) ?? Boxes.Of(asker));
        var group = Place(within).OpenGroup();
        var name = within is null ? $"{seq}" : $"{within}/{seq}";
        group.Reached += reached => _ = Say(new Message(HalProtocol.GroupReached, tell, name)
        {
            Cause = seq, Attrs = Attrs.None.With(HalProtocol.Group, name).With(HalProtocol.Cap, reached.Kind.ToString()).With(HalProtocol.For, asker),
        });
        try
        {
            var held = group.Cap(caps);
            table[name] = new Held(asker, group);
            return new(null, HalProtocol.ToBody(new GroupOpened(name, Answered(held))), After: delivered => delivered ? Task.CompletedTask : Forget(name));
        }
        catch (Exception)
        {
            await Quietly(group).ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>The tree is held before the answer, so a principal's end or the stop reaches it; its end is watched once the answer is delivered, so the
    /// record holds the start's done before its end, and a tree whose answer reached no one is forgotten, no end told.</summary>
    Reply Start(Message m, long seq, long asker)
    {
        var program = Text(m, HalProtocol.Program) ?? throw new ArgumentException("the act names no program");
        var group = Text(m, HalProtocol.Group);
        var (args, cwd, variables, tell, place) =
            (Texts(m, HalProtocol.Args), PathOf(m, HalProtocol.Cwd), Variables(m), Text(m, HalProtocol.Tell) ?? Boxes.Of(asker), Place(group));
        var started = place.Start(new StartSpec(program, args, variables, cwd));
        if (started is StartResult.NotStarted no) return Reply.Failed(no.Why, no.Detail);
        var tree = ((StartResult.Started)started).Tree;
        var name = group is null ? $"{seq}" : $"{group}/{seq}";
        table[name] = new Held(asker, tree);
        return new(null, HalProtocol.ToBody(new ProgramStarted(name, tree.Id)), new ProgramStreams(tree.Input, tree.Output, tree.Error, () => _ = Quietly(tree)),
            delivered =>
            {
                if (!delivered) return Forget(name);
                _ = Watch(name, tree, new Message(HalProtocol.ProcEnded, tell, name)
                {
                    Cause = seq, Attrs = Attrs.None.With(HalProtocol.Tree, name).With(HalProtocol.Program, program).With(HalProtocol.For, asker),
                });
                return Task.CompletedTask;
            });
    }

    /// <summary>A tree leaves at its end, which is told as the event given, with how it ended.</summary>
    async Task Watch(string name, ITree tree, Message ended)
    {
        var exit = await tree.Exited.ConfigureAwait(false);
        table.TryRemove(name, out _);
        await Say(ended with { Attrs = ended.Attrs.With(HalProtocol.End, exit.Kind.ToString()).With(HalProtocol.Code, exit.Code) }).ConfigureAwait(false);
    }

    /// <summary>An event, Hal's own message, judged and kept by the record (one refused is a row as well); none once Daoris stops.</summary>
    async Task Say(Message m)
    {
        if (stopping) return;
        try { await seat.SendAsync(m).ConfigureAwait(false); }
        catch (Exception) { }   // the kernel stopped
    }

    /// <summary>A principal ended: its groups and trees leave the table as the row is read, and are disposed off the reader, each tree's end told; then
    /// the kernel's row is settled.</summary>
    public async Task Ended(long owner, Func<Task> settle)
    {
        var theirs = Leave((_, held) => held.Owner == owner);
        await Task.Yield();
        await Task.WhenAll(theirs.Select(Quietly)).ConfigureAwait(false);
        try { await settle().ConfigureAwait(false); }
        catch (Exception) { }   // the kernel stopped
    }

    /// <summary>Daoris stops: every group and tree the table holds, nested ones included, leaves it and is disposed once, and no end is told.</summary>
    public Task Stop()
    {
        stopping = true;
        return Task.WhenAll(Leave((_, _) => true).Select(Quietly));
    }

    Task Forget(string name) => table.TryRemove(name, out var held) ? Quietly(held.Thing) : Task.CompletedTask;

    IAsyncDisposable[] Leave(Func<string, Held, bool> which) =>
        [.. table.Where(p => which(p.Key, p.Value) && table.TryRemove(p.Key, out _)).Select(p => p.Value.Thing)];

    static async Task Quietly(IAsyncDisposable thing)
    {
        try { await thing.DisposeAsync().ConfigureAwait(false); }
        catch (Exception) { }   // a group's failed kill is its own; the rest go on
    }

    /// <summary>The group an act opens or starts in, or the machine's place.</summary>
    IProcesses Place(string? group) => group is null ? processes : Find<IGroup>(group);

    T Named<T>(Message m, string attribute) where T : class => Find<T>(Text(m, attribute) ?? throw new ArgumentException($"the act names no {attribute}"));

    /// <summary>A group or tree by its name: one unknown is NotFound.</summary>
    T Find<T>(string name) where T : class =>
        table.TryGetValue(name, out var held) && held.Thing is T thing ? thing : throw new KeyNotFoundException($"Hal holds no such thing as '{name}'");

    /// <summary>A start's environment, its `env` each `NAME=value` split at its first `=`, as a process's environment block is.</summary>
    static Dictionary<string, string> Variables(Message m) => Texts(m, HalProtocol.Env)
        .Select(v => v.IndexOf('=') is var at and >= 0 ? (Name: v[..at], Value: v[(at + 1)..]) : throw new ArgumentException($"'{v}' is not NAME=value"))
        .ToDictionary(v => v.Name, v => v.Value, StringComparer.Ordinal);

    static Caps CapsOf(Message m)
    {
        var caps = new Caps(Whole(m, HalProtocol.MemoryNotice, long.MaxValue), Number(m, HalProtocol.Processors), (int?)Whole(m, HalProtocol.Processes, int.MaxValue));
        return caps.Invalid() is { } why ? throw new ArgumentException(why) : caps;
    }

    static GroupCaps Answered(Caps held) => new(held.MemoryNotice, held.Processors, held.Processes);

    static long? Whole(Message m, string name, long most) =>
        Number(m, name) is not { } n ? null : n == Math.Floor(n) && Math.Abs(n) < most ? (long)n : throw new ArgumentException($"{name} is a whole number");
}
