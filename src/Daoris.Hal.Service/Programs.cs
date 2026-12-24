using System.Diagnostics;
using Daoris.Hal.Protocol;
using Daoris.Kernel;
using static Daoris.Hal.Service.Attributes;

namespace Daoris.Hal.Service;

/// <summary>The groups the Hal service opened and the programs it started, and the acts on them (`38-hal-service.md`, section 6). Each is held in the
/// table under its opener or starter, whose end ends it.</summary>
sealed class Programs(Table table, IProcesses processes, ILoad? load, Func<IReadOnlyDictionary<string, string>>? person, TimeProvider clock)
{
    readonly long began = clock.GetTimestamp();
    readonly Dictionary<string, ProgramReading> running = [];
    readonly Queue<ProgramReading> recent = [];

    /// <summary>The group an act names, whose acts run in order.</summary>
    public static object[] Reach(Message m) => m.Attrs[HalProtocol.AttrNames.Group] is Value.Text name ? [name.V] : [];

    public async Task<Reply> Act(Read taken, long asker)
    {
        var (m, seq) = (taken.Message.Message, taken.Message.Seq);
        try
        {
            switch (m.Kind)
            {
                case HalProtocol.Load: return Load(taken.Attachment as LoadGroups);
                case HalProtocol.OpenGroup:
                    var name = GroupName(m);
                    return table.Open(name, asker, processes.OpenGroup)
                        ? new(null, "", After: accepted => accepted ? Task.CompletedTask : table.EndGroup(name))
                        : Reply.Failed(FileFaultKind.Taken, $"'{name}' is held or barred");
                case HalProtocol.EndGroup:
                    var ended = await table.EndGroup(GroupName(m)).ConfigureAwait(false);
                    return new(null, HalProtocol.ToBody(ended is null ? null : Used(ended)));
                case HalProtocol.Start: return Start(m, seq, asker);
                case HalProtocol.Environment: return await EnvironmentAsync(m, taken.Ended).ConfigureAwait(false);
                case HalProtocol.Sites:
                    return new(null, HalProtocol.ToBody(processes.Sites is { } sites
                        ? new ProgramSites(sites.Here, [.. sites.List().Select(s => new ProgramSite(s.Id, s.Name))]) : new("", [])));
                default: throw new UnreachableException($"{m.Kind} passed the service's kinds");
            }
        }
        catch (KeyNotFoundException e) when (m.Kind != HalProtocol.EndGroup) { return Reply.Failed(FileFaultKind.NotFound, e.Message); }
        catch (ArgumentException e) { return Reply.Failed(FileFaultKind.BadName, e.Message); }
        catch (ObjectDisposedException e) { return Reply.Failed(StartFailure.GroupEnded, e.Message); }
        catch (Exception e) { return Reply.Failed(FileFaultKind.Other, e.Message); }
    }

    /// <summary>A site can take a minute to start. The platform goes on reading it for the next to ask, while this act, and with it the service's stop,
    /// waits no longer than its own caller.</summary>
    async Task<Reply> EnvironmentAsync(Message m, CancellationToken ended)
    {
        if (Text(m, HalProtocol.AttrNames.Site) is not { } site)
            return new(null, HalProtocol.ToBody(Here()));
        var again = Text(m, HalProtocol.AttrNames.Again) == "true";
        return processes.Sites is null ? Reply.Failed(StartFailure.NotFound, $"'{site}' is not on this computer")
            : await processes.Sites.OpenAsync(site, again, ended).ConfigureAwait(false) switch
            {
                SiteResult.Read { Reading: var read } => new(null, HalProtocol.ToBody(new ProgramEnvironment(read.Environment, read.VariableNames)
                {
                    Site = new(site, read.Home, [.. read.Roots.Select(r => new SharedFolder(r.Here, r.There))])
                        { Name = processes.Sites.List().FirstOrDefault(s => s.Id == site)?.Name },
                    LoopbackGet = read.LoopbackGet,
                })),
                SiteResult.NotRead { Why: SiteFailure.Missing } missing => Reply.Failed(StartFailure.NotFound, missing.Detail),
                SiteResult.NotRead failed => Reply.Failed(StartFailure.System, failed.Detail),
                var other => throw new UnreachableException($"{other} is no reading"),
            };
    }

    // Read at every asking: what the person installed since Daoris opened is found by the next program.
    ProgramEnvironment Here()
    {
        var needed = processes.RequiredEnvironment;
        var all = new ProgramEnvironment(needed, processes.VariableNames) { Needed = [.. needed.Keys] };
        return person is null ? all : all with { Variables = new ProgramEnvironment(person(), processes.VariableNames).Start(needed) };
    }

    static string GroupName(Message m) => Table.GroupName(Text(m, HalProtocol.AttrNames.Group));

    Reply Load(LoadGroups? groups)
    {
        if (load is null) return new(null, "");
        var live = new Dictionary<string, GroupUsage>();
        foreach (var (name, group) in table.LiveGroups(groups?.Names ?? [])) live[name] = Used(group);
        var m = load.Machine();
        lock (running)
            return new(null, "", new MachineReading(m.MemoryTotal, m.MemoryAvailable, m.ProcessorBusy, m.ProcessorTime,
                m.Processors, live, clock.GetElapsedTime(began)) { Programs = [.. running.Values, .. recent.Reverse()] });
    }

    static GroupUsage Used(IGroup group)
    {
        var usage = group.Measure();
        return new(usage.Memory, usage.MemoryPeak, usage.Processor, usage.Processes) { Partial = usage.Partial };
    }

    /// <summary>The tree is held before the answer, so a consumer's end or the stop reaches it; its end is awaited once the answer is accepted, so the
    /// record holds the start's done before its end, and a tree whose answer reached no one is forgotten, no end told.</summary>
    Reply Start(Message m, long seq, long asker)
    {
        var program = Text(m, HalProtocol.AttrNames.Program) ?? throw new ArgumentException("the act names no program");
        var group = Text(m, HalProtocol.AttrNames.Group);
        var grace = new Grace(Span(m, HalProtocol.AttrNames.AfterInput), Span(m, HalProtocol.AttrNames.AfterAsk));
        var tell = Told(m, asker);
        var tag = Text(m, HalProtocol.AttrNames.Tag);
        var spec = new StartSpec(program, Texts(m, HalProtocol.AttrNames.Args), Variables(m), PathOf(m, HalProtocol.AttrNames.Cwd))
            { Site = Text(m, HalProtocol.AttrNames.Site) };
        var started = group is null ? processes.Start(spec) : table.Group(Table.GroupName(group)).Start(spec);
        if (started is StartResult.NotStarted no) return Reply.Failed(no.Why, no.Detail);
        var tree = ((StartResult.Started)started).Tree;
        var name = Table.Generated(seq, group);
        var (drop, answer) = table.HoldTree(name, asker, tree, grace);
        var streams = new ProgramStreams(tree.Input, tree.Output, tree.Error, drop);
        return new(null, HalProtocol.ToBody(new ProgramStarted(name, tree.Id)), streams,
            accepted =>
            {
                answer(accepted);
                if (!accepted) return Task.CompletedTask;
                lock (running) running[name] = new(name, tree.Id, program, clock.GetUtcNow());
                var attrs = Attrs.None.With(HalProtocol.AttrNames.Tree, name).With(HalProtocol.AttrNames.Program, program).With(HalProtocol.AttrNames.For, asker);
                _ = TellExit(name, tree, new Message(HalProtocol.ProcEnded, name)
                {
                    About = tell, Re = seq, Attrs = tag is null ? attrs : attrs.With(HalProtocol.AttrNames.Tag, tag),
                });
                return Task.CompletedTask;
            });
    }

    /// <summary>A tree leaves at its end, which is told as the event given, with how it ended.</summary>
    async Task TellExit(string name, ITree tree, Message ended)
    {
        var exit = await tree.Exited.ConfigureAwait(false);
        lock (running)
        {
            var program = running[name];
            running.Remove(name);
            recent.Enqueue(program with { End = exit.Kind.ToString(), Code = exit.Code, Ended = clock.GetUtcNow() });
            if (recent.Count > 50) recent.Dequeue();
        }
        table.Leave(name, tree);
        await table.Say(ended with { Attrs = ended.Attrs.With(HalProtocol.AttrNames.End, exit.Kind.ToString()).With(HalProtocol.AttrNames.Code, exit.Code) }).ConfigureAwait(false);
    }

    /// <summary>A part of the grace, whole milliseconds. A start that does not say is refused: only its starter knows.</summary>
    static TimeSpan Span(Message m, string name) =>
        Whole(m, name, int.MaxValue) is { } ms and >= 0 ? TimeSpan.FromMilliseconds(ms) : throw new ArgumentException($"the start gives no {name}");

    /// <summary>A start's environment, its `env` each `NAME=value` split at its first `=`, as a process's environment block is.</summary>
    static Dictionary<string, string> Variables(Message m) => Texts(m, HalProtocol.AttrNames.Env)
        .Select(v => v.IndexOf('=') is var at and >= 0 ? (Name: v[..at], Value: v[(at + 1)..]) : throw new ArgumentException($"'{v}' is not NAME=value"))
        .ToDictionary(v => v.Name, v => v.Value, StringComparer.Ordinal);
}
