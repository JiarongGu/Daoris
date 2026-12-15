using System.Diagnostics;
using Daoris.Hal.Protocol;
using Daoris.Kernel;
using static Daoris.Hal.Service.Attributes;

namespace Daoris.Hal.Service;

/// <summary>The groups the Hal service opened and the programs it started, and the acts on them (`38-hal-service.md`, section 6). Each is held in the
/// table under its opener or starter, whose end ends it.</summary>
sealed class Programs(Table table, IProcesses processes)
{
    public static bool Within(string name, string around) => name == around || name.StartsWith(around + "/", StringComparison.Ordinal);

    public static object[] Reach(Message m)
    {
        var key = m.Kind is HalProtocol.StopTree or HalProtocol.KillTree ? HalProtocol.AttrNames.Tree : HalProtocol.AttrNames.Group;
        if (m.Attrs[key] is not Value.Text name) return [];
        return m.Kind == HalProtocol.OpenGroup && m.Attrs[HalProtocol.AttrNames.In] is Value.Text parent ? [name.V, parent.V] : [name.V];
    }

    public async Task<Reply> Act(Read taken, long asker)
    {
        var (m, seq) = (taken.Message.Message, taken.Message.Seq);
        try
        {
            switch (m.Kind)
            {
                case HalProtocol.OpenGroup: return await Open(m, seq, asker).ConfigureAwait(false);
                case HalProtocol.CapGroup:
                    var caps = CapsOf(m);
                    return new(null, HalProtocol.ToBody(Answered(Named<IGroup>(m, HalProtocol.AttrNames.Group).Cap(caps))));
                case HalProtocol.StopGroup: Named<IGroup>(m, HalProtocol.AttrNames.Group).RequestStop(); break;
                case HalProtocol.KillGroup: Named<IGroup>(m, HalProtocol.AttrNames.Group).Kill(); break;
                case HalProtocol.EndGroup:
                    await table.EndGroup(GroupName(m)).ConfigureAwait(false);
                    break;
                case HalProtocol.Start: return Start(m, seq, asker);
                case HalProtocol.StopTree: Named<ITree>(m, HalProtocol.AttrNames.Tree).RequestStop(); break;
                case HalProtocol.KillTree: Named<ITree>(m, HalProtocol.AttrNames.Tree).Kill(); break;
                case HalProtocol.Environment: return new(null, HalProtocol.ToBody(processes.RequiredEnvironment));
                default: throw new UnreachableException($"{m.Kind} passed the service's kinds");
            }
            return new(null, "");
        }
        catch (KeyNotFoundException e) when (m.Kind != HalProtocol.EndGroup) { return Reply.Failed(FileFaultKind.NotFound, e.Message); }
        catch (ArgumentException e) { return Reply.Failed(FileFaultKind.BadName, e.Message); }
        catch (ObjectDisposedException e) { return Reply.Failed(StartFailure.GroupEnded, e.Message); }
        catch (Exception e) { return Reply.Failed(FileFaultKind.Other, e.Message); }
    }

    static string GroupName(Message m) => Text(m, HalProtocol.AttrNames.Group) is { Length: > 0 } name
        ? name : throw new ArgumentException("the act names no group");

    async Task<Reply> Open(Message m, long seq, long asker)
    {
        var name = GroupName(m);
        var within = Text(m, HalProtocol.AttrNames.In);
        if (within is not null && (name == within || !Within(name, within))) throw new ArgumentException("the name must be under its parent");
        var (caps, tell) = (CapsOf(m), Told(m, asker));
        if (table.Open(name, asker, () => Place(within).OpenGroup()) is not { } group)
            return Reply.Failed(FileFaultKind.Taken, $"'{name}' is held or barred");
        try
        {
            group.Reached += reached => _ = table.Say(new Message(HalProtocol.GroupReached, name)
            {
                About = tell, Re = seq, Attrs = Attrs.None.With(HalProtocol.AttrNames.Group, name).With(HalProtocol.AttrNames.Cap, reached.Kind.ToString()).With(HalProtocol.AttrNames.For, asker),
            });
            var held = group.Cap(caps);
            return new(null, HalProtocol.ToBody(new GroupOpened(name, Answered(held))), After: accepted => accepted ? Task.CompletedTask : table.EndGroup(name));
        }
        catch (Exception)
        {
            await table.EndGroup(name).ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>The tree is held before the answer, so a consumer's end or the stop reaches it; its end is awaited once the answer is accepted, so the
    /// record holds the start's done before its end, and a tree whose answer reached no one is forgotten, no end told.</summary>
    Reply Start(Message m, long seq, long asker)
    {
        var program = Text(m, HalProtocol.AttrNames.Program) ?? throw new ArgumentException("the act names no program");
        var group = Text(m, HalProtocol.AttrNames.Group);
        var (args, cwd, variables, tell, place) =
            (Texts(m, HalProtocol.AttrNames.Args), PathOf(m, HalProtocol.AttrNames.Cwd), Variables(m), Told(m, asker), Place(group));
        var started = place.Start(new StartSpec(program, args, variables, cwd));
        if (started is StartResult.NotStarted no) return Reply.Failed(no.Why, no.Detail);
        var tree = ((StartResult.Started)started).Tree;
        var name = table.Hold(group is null ? $"{seq}" : $"{group}/{seq}", asker, tree);
        return new(null, HalProtocol.ToBody(new ProgramStarted(name, tree.Id)), new ProgramStreams(tree.Input, tree.Output, tree.Error, () => _ = Table.DropStreams(tree)),
            accepted =>
            {
                if (!accepted)
                {
                    table.RejectTree(name, tree);
                    return Task.CompletedTask;
                }
                _ = TellExit(name, tree, new Message(HalProtocol.ProcEnded, name)
                {
                    About = tell, Re = seq, Attrs = Attrs.None.With(HalProtocol.AttrNames.Tree, name).With(HalProtocol.AttrNames.Program, program).With(HalProtocol.AttrNames.For, asker),
                });
                return Task.CompletedTask;
            });
    }

    /// <summary>A tree leaves at its end, which is told as the event given, with how it ended.</summary>
    async Task TellExit(string name, ITree tree, Message ended)
    {
        var exit = await tree.Exited.ConfigureAwait(false);
        table.Leave(name, tree);
        await table.Say(ended with { Attrs = ended.Attrs.With(HalProtocol.AttrNames.End, exit.Kind.ToString()).With(HalProtocol.AttrNames.Code, exit.Code) }).ConfigureAwait(false);
    }

    /// <summary>The group an act opens or starts in, or the machine's place.</summary>
    IProcesses Place(string? group) => group is null ? processes : table.Find<IGroup>(group);

    T Named<T>(Message m, string attribute) where T : class => table.Find<T>(Text(m, attribute) ?? throw new ArgumentException($"the act names no {attribute}"));

    /// <summary>A start's environment, its `env` each `NAME=value` split at its first `=`, as a process's environment block is.</summary>
    static Dictionary<string, string> Variables(Message m) => Texts(m, HalProtocol.AttrNames.Env)
        .Select(v => v.IndexOf('=') is var at and >= 0 ? (Name: v[..at], Value: v[(at + 1)..]) : throw new ArgumentException($"'{v}' is not NAME=value"))
        .ToDictionary(v => v.Name, v => v.Value, StringComparer.Ordinal);

    static Caps CapsOf(Message m)
    {
        var caps = new Caps(Whole(m, HalProtocol.AttrNames.MemoryNotice, long.MaxValue), Number(m, HalProtocol.AttrNames.Processors), (int?)Whole(m, HalProtocol.AttrNames.Processes, int.MaxValue));
        return caps.Invalid() is { } why ? throw new ArgumentException(why) : caps;
    }

    static GroupCaps Answered(Caps held) => new(held.MemoryNotice, held.Processors, held.Processes);
}
