using System.Collections.Concurrent;
using System.Collections.Immutable;
using Daoris.Hal.Protocol;
using Daoris.Kernel;
using static Daoris.Hal.Service.HalService;

namespace Daoris.Hal.Service;

/// <summary>The groups the Hal service opened and the programs it started, by name, and the acts on them (`38-hal-service.md`, section 6). Each is its
/// opener's or starter's, and an act on it names that owner; whose acts may reach whose things is the rules' to say, never the service's.</summary>
sealed class Programs(Seat seat, IProcesses processes)
{
    readonly ConcurrentDictionary<string, Held> table = new(StringComparer.Ordinal);
    volatile bool stopping;

    sealed record Held(long Owner, IAsyncDisposable Thing, string Tell, long Request, string Program = "");

    public static bool Within(string name, string around) => name == around || name.StartsWith(around + "/", StringComparison.Ordinal);

    public static object[] Reach(Message m) =>
        m.Attrs[m.Kind switch { HalProtocol.OpenGroup => HalProtocol.In, HalProtocol.StopTree or HalProtocol.KillTree => HalProtocol.Tree, _ => HalProtocol.Group }]
            is Value.Text name ? [name.V] : [];

    /// <summary>The principal the kernel says ended (a row it wrote, of kind `kernel.ended`, carrying `principal`), or none.</summary>
    public static long? EndOf(Stored row) =>
        row.From is null && row.Message.Kind == Kinds.Ended && row.Message.Attrs["principal"] is Value.Number id ? (long)id.V : null;

    /// <summary>An act on a group or a program; none where it is left unanswered, its request having ended before the program was handed over.</summary>
    public async Task<Reply?> Act(Taken taken, long asker)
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
                    table.TryRemove(m.Subject, out _);
                    await ending.DisposeAsync().ConfigureAwait(false);
                    break;
                case HalProtocol.Start: return await Start(m, seq, asker, taken.Attachment as ProgramEnvironment, taken.Ended).ConfigureAwait(false);
                case HalProtocol.StopTree: Named<ITree>(m, HalProtocol.Tree).RequestStop(); break;
                case HalProtocol.KillTree: Named<ITree>(m, HalProtocol.Tree).Kill(); break;
                default:
                    Subject(m, null);
                    return new(null, HalProtocol.ToBody(processes.RequiredEnvironment));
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
        Subject(m, within);
        var (caps, tell) = (CapsOf(m), Text(m, HalProtocol.Tell) ?? Boxes.Of(asker));
        var group = Place(m, within).OpenGroup();
        var name = within is null ? $"{seq}" : $"{within}/{seq}";
        group.Reached += reached => _ = Say(new Message(HalProtocol.GroupReached, tell, name)
        {
            Cause = seq, Attrs = Attrs.None.With(HalProtocol.Group, name).With(HalProtocol.Cap, reached.Kind.ToString()).With(HalProtocol.For, asker),
        });
        try
        {
            var held = group.Cap(caps);
            table[name] = new Held(asker, group, tell, seq);
            return new(null, HalProtocol.ToBody(new GroupOpened(name, Answered(held))), Undelivered: () => Forget(name));
        }
        catch (Exception)
        {
            await Quietly(group).ConfigureAwait(false);
            throw;
        }
    }

    async Task<Reply?> Start(Message m, long seq, long asker, ProgramEnvironment? given, CancellationToken ended)
    {
        var program = Text(m, HalProtocol.Program) ?? throw new ArgumentException("a start names its program");
        Subject(m, program);
        var (names, values) = (Texts(m, HalProtocol.Env), given?.Values ?? new Dictionary<string, string>());
        if (names.Length != values.Count || !values.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(names))
            throw new ArgumentException("the environment's names are not the act's env");
        var group = Text(m, HalProtocol.Group);
        var spec = new StartSpec(program, Texts(m, HalProtocol.Args), values, PathOf(m, HalProtocol.Cwd));
        var tell = Text(m, HalProtocol.Tell) ?? Boxes.Of(asker);
        var started = Place(m, group).Start(spec);
        if (started is StartResult.NotStarted no) return Reply.Failed(no.Why, no.Detail);
        var tree = ((StartResult.Started)started).Tree;
        if (ended.IsCancellationRequested)
        {
            await Quietly(tree).ConfigureAwait(false);
            return null;
        }
        var name = group is null ? $"{seq}" : $"{group}/{seq}";
        var held = table[name] = new Held(asker, tree, tell, seq, program);
        _ = Watch(name, held, tree);
        return new(null, HalProtocol.ToBody(new ProgramStarted(name, tree.Id)), new ProgramStreams(tree.Input, tree.Output, tree.Error, () => _ = Quietly(tree)));
    }

    async Task Watch(string name, Held held, ITree tree)
    {
        var exit = await tree.Exited.ConfigureAwait(false);
        table.TryRemove(name, out _);
        await Say(new Message(HalProtocol.ProcEnded, held.Tell, name)
        {
            Cause = held.Request, Key = $"ended:{name}",
            Attrs = Attrs.None.With(HalProtocol.Tree, name).With(HalProtocol.End, exit.Kind.ToString()).With(HalProtocol.Code, exit.Code)
                .With(HalProtocol.Program, held.Program).With(HalProtocol.For, held.Owner),
        }).ConfigureAwait(false);
    }

    /// <summary>An event, Hal's own message, judged and kept by the record (one refused is a row as well); none once Daoris stops.</summary>
    async Task Say(Message m)
    {
        if (stopping) return;
        try { await seat.SendAsync(m).ConfigureAwait(false); }
        catch (Exception) { }   // the kernel stopped
    }

    /// <summary>A principal ended: its groups and trees leave at once and are disposed, each tree's end told; then the kernel's row is settled.</summary>
    public async Task Ended(long owner, Func<Task> settle)
    {
        await Task.WhenAll(Leave((_, held) => held.Owner == owner).Select(Quietly)).ConfigureAwait(false);
        try { await settle().ConfigureAwait(false); }
        catch (Exception) { }   // the kernel stopped
    }

    /// <summary>Daoris stops: every outermost group and loose tree is disposed, and no end is told.</summary>
    public Task Stop()
    {
        stopping = true;
        return Task.WhenAll(Leave((name, _) => !name.Contains('/')).Select(Quietly));
    }

    Task Forget(string name) => table.TryRemove(name, out var held) ? Quietly(held.Thing) : Task.CompletedTask;

    IAsyncDisposable[] Leave(Func<string, Held, bool> which) =>
        [.. table.Where(p => which(p.Key, p.Value) && table.TryRemove(p.Key, out _)).Select(p => p.Value.Thing)];

    static async Task Quietly(IAsyncDisposable thing)
    {
        try { await thing.DisposeAsync().ConfigureAwait(false); }
        catch (Exception) { }   // a group's failed kill is its own; the rest go on
    }

    /// <summary>The group an act opens or starts in, or the machine's place, where it names no owner.</summary>
    IProcesses Place(Message m, string? group) =>
        group is not null ? Owned<IGroup>(m, group)
        : m.Attrs[HalProtocol.Owner] is null ? processes : throw new ArgumentException("an act in the machine's place names no owner");

    T Named<T>(Message m, string attribute) where T : class => Owned<T>(m, Subject(m, Text(m, attribute) ?? throw new ArgumentException($"the act names no {attribute}")));

    /// <summary>A group or tree by its name, the act's `owner` its owner: one unknown is NotFound, another's BadName.</summary>
    T Owned<T>(Message m, string name) where T : class =>
        !table.TryGetValue(name, out var held) || held.Thing is not T thing ? throw new KeyNotFoundException($"Hal holds no such thing as '{name}'")
        : Number(m, HalProtocol.Owner) != held.Owner ? throw new ArgumentException($"'{name}' is not the owner's given") : thing;

    /// <summary>The subject an act carries, the name it acts on (the address where it acts in the machine's place), as a file act's carries its path.</summary>
    static string Subject(Message m, string? name) =>
        m.Subject == (name ?? HalProtocol.Address) ? m.Subject : throw new ArgumentException($"the subject '{m.Subject}' is not '{name ?? HalProtocol.Address}'");

    static Caps CapsOf(Message m)
    {
        var caps = new Caps(Whole(m, HalProtocol.MemoryNotice, long.MaxValue), Number(m, HalProtocol.Processors), (int?)Whole(m, HalProtocol.Processes, int.MaxValue));
        return caps.Invalid() is { } why ? throw new ArgumentException(why) : caps;
    }

    static GroupCaps Answered(Caps held) => new(held.MemoryNotice, held.Processors, held.Processes);

    static long? Whole(Message m, string name, long most) =>
        Number(m, name) is not { } n ? null : n == Math.Floor(n) && Math.Abs(n) < most ? (long)n : throw new ArgumentException($"{name} is a whole number");

    static double? Number(Message m, string name) => m.Attrs[name] switch { null => null, Value.Number n => n.V, _ => throw new ArgumentException($"{name} is a number") };

    static ImmutableArray<string> Texts(Message m, string name) =>
        m.Attrs[name] switch { null => [], Value.Texts l => l.V, _ => throw new ArgumentException($"{name} is a list of texts") };
}
