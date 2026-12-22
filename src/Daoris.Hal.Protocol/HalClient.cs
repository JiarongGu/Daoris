using System.Text.Json;
using Daoris.Kernel;

namespace Daoris.Hal.Protocol;

/// <summary>A caller's calls to the Hal service, each one call of its own handle (<see cref="Handle.CallAsync"/>), with its deadline, the time by which the
/// service must take the act, and, to send an act again after Busy or AtCap, the time it is due. A call returns the service's answer, or
/// what the kernel said first; its token withdraws the act. The kernel matches the answer, so a caller needs no loop.</summary>
public sealed class HalClient(Handle handle)
{
    public Task<CallResult<FileEntry>> StatAsync(string path, DateTimeOffset deadline, DateTimeOffset? due = null, CancellationToken cancel = default) =>
        Call(File(HalProtocol.Stat, path), deadline, due, null, cancel, body => body.Length > 0 ? HalProtocol.FromBody<FileEntry>(body) : null);

    /// <summary>The content travels beside the act, never in the record: from the send on it is the Hal service's, or the kernel's to dispose.</summary>
    public Task<CallResult> WriteWholeAsync(string path, Stream content, DateTimeOffset deadline, DateTimeOffset? due = null, CancellationToken cancel = default) =>
        Plain(File(HalProtocol.Write, path), deadline, due, content, cancel);

    public Task<CallResult> CreateFolderAsync(string path, DateTimeOffset deadline, DateTimeOffset? due = null, CancellationToken cancel = default) =>
        Plain(File(HalProtocol.Folder, path), deadline, due, null, cancel);

    public Task<CallResult> MoveAsync(string path, string target, DateTimeOffset deadline, DateTimeOffset? due = null, CancellationToken cancel = default) =>
        Plain(File(HalProtocol.Move, path, (HalProtocol.AttrNames.Target, Value.Of(target))), deadline, due, null, cancel);

    /// <summary>With a directory identity, delete that tree in one pass. The caller decides when a retry is safe.</summary>
    public Task<CallResult> DeleteAsync(string path, DateTimeOffset deadline, bool recursive = false, DateTimeOffset? due = null,
        CancellationToken cancel = default, string? identity = null) =>
        Plain(File(HalProtocol.Delete, path, (HalProtocol.AttrNames.Recursive, recursive ? Value.Of("true") : null),
            (HalProtocol.AttrNames.Identity, Of(identity))), deadline, due, null, cancel);

    /// <summary>Open once in this Hal. Append one nonempty component without a leading '~' to the parent, separated by '/'. A cap reached
    /// is told the consumer `tell` names, or the caller.</summary>
    public Task<CallResult<GroupOpened>> OpenGroupAsync(string group, DateTimeOffset deadline, string? within = null, GroupCaps? caps = null, long? tell = null,
        CancellationToken cancel = default) =>
        Call(On(HalProtocol.OpenGroup, HalProtocol.AttrNames.Group, group, [(HalProtocol.AttrNames.In, Of(within)), (HalProtocol.AttrNames.Tell, Of(tell)), .. Capped(caps ?? new())]),
            deadline, null, null, cancel, HalProtocol.FromBody<GroupOpened>);

    /// <summary>The group's caps from now on, the whole set in place of the last.</summary>
    public Task<CallResult<GroupCaps>> CapGroupAsync(string group, GroupCaps caps, DateTimeOffset deadline, CancellationToken cancel = default) =>
        Call(On(HalProtocol.CapGroup, HalProtocol.AttrNames.Group, group, Capped(caps)), deadline, null, null, cancel, HalProtocol.FromBody<GroupCaps>);

    /// <summary>Asks every program in the group and in its groups to stop.</summary>
    public Task<CallResult> StopGroupAsync(string group, DateTimeOffset deadline, CancellationToken cancel = default) =>
        Plain(On(HalProtocol.StopGroup, HalProtocol.AttrNames.Group, group), deadline, null, null, cancel);

    /// <summary>Ends every program in the group and in its groups; the group goes on.</summary>
    public Task<CallResult> KillGroupAsync(string group, DateTimeOffset deadline, CancellationToken cancel = default) =>
        Plain(On(HalProtocol.KillGroup, HalProtocol.AttrNames.Group, group), deadline, null, null, cancel);

    /// <summary>Only a platform without a load port answers done without a reading.</summary>
    public async Task<CallResult<MachineReading>> LoadAsync(IEnumerable<string> groups, DateTimeOffset deadline, CancellationToken cancel = default)
    {
        var answer = await Ask(Act(HalProtocol.Load, HalProtocol.Machine, []), deadline, null, new LoadGroups([.. groups]), cancel).ConfigureAwait(false);
        var result = Read(answer, _ => answer.Attachment as MachineReading);
        if (result.Value is not null || answer.Attachment is null) return result;
        answer.Attachment.Dispose();
        return result.Done ? new(Fault.Other, "unexpected load attachment") : result;
    }

    /// <summary>Prove the group gone, bar its name and return its final reading. An absent group gives no reading.</summary>
    public Task<CallResult<GroupUsage>> EndGroupAsync(string group, DateTimeOffset deadline, CancellationToken cancel = default) =>
        Call<GroupUsage>(On(HalProtocol.EndGroup, HalProtocol.AttrNames.Group, group), deadline, null, null, cancel, HalProtocol.FromBody<GroupUsage>);

    /// <summary>Starts the program, as the platform takes it (a bare name found on the environment's PATH, or a path in the system's spelling), in the
    /// group named, or in the machine's place. Its environment travels in the act as its arguments do, each variable as `NAME=value`. Done: the tree's
    /// name, the process id and the program's streams, the caller's to dispose, which lets the program go. Its end is told the consumer `tell` names, or
    /// the caller.
    /// A variable whose name holds `=` would arrive as another variable: it is Unrepresentable, and nothing is sent.</summary>
    public Task<CallResult<ProgramStarted>> StartAsync(string program, IReadOnlyList<string> args, string cwd, IReadOnlyDictionary<string, string> environment,
        DateTimeOffset deadline, string? group = null, long? tell = null, DateTimeOffset? due = null, CancellationToken cancel = default, long? forReceipt = null)
    {
        if (environment.Keys.FirstOrDefault(name => name.Contains('=')) is { } split)
            return Task.FromResult(new CallResult<ProgramStarted>(Fault.Unrepresentable, $"the variable name '{split}' holds '=' and cannot be carried"));
        var act = Act(HalProtocol.Start, program, [
            (HalProtocol.AttrNames.Program, Value.Of(program)), (HalProtocol.AttrNames.Args, Value.List(args)), (HalProtocol.AttrNames.Cwd, Value.Of(cwd)),
            (HalProtocol.AttrNames.Env, Value.List(environment.OrderBy(v => v.Key, StringComparer.Ordinal).Select(v => $"{v.Key}={v.Value}"))),
            (HalProtocol.AttrNames.Group, Of(group)), (HalProtocol.AttrNames.Tell, Of(tell)),
        ]);
        return Beside<ProgramStarted, ProgramStreams>(act, deadline, due, cancel,
            (body, streams) => HalProtocol.FromBody<ProgramStarted>(body) is { } started ? started with { Streams = streams } : null, forReceipt);
    }

    /// <summary>Asks the program and all it started to stop; killing it after, at the grace it chooses, is the caller's.</summary>
    public Task<CallResult> StopAsync(string tree, DateTimeOffset deadline, CancellationToken cancel = default) =>
        Plain(On(HalProtocol.StopTree, HalProtocol.AttrNames.Tree, tree), deadline, null, null, cancel);

    public Task<CallResult> KillAsync(string tree, DateTimeOffset deadline, CancellationToken cancel = default) =>
        Plain(On(HalProtocol.KillTree, HalProtocol.AttrNames.Tree, tree), deadline, null, null, cancel);

    /// <summary>What the platform needs in every program's environment and how it names variables, for the caller to build its starts over
    /// (<see cref="ProgramEnvironment.Start"/>): the service adds nothing the gate did not read.</summary>
    public Task<CallResult<ProgramEnvironment>> EnvironmentAsync(DateTimeOffset deadline, CancellationToken cancel = default) =>
        Call(Act(HalProtocol.Environment, HalProtocol.Machine, []), deadline, null, null, cancel, HalProtocol.FromBody<ProgramEnvironment>);

    /// <summary>A service's own lease on the folder, which need not be there yet: its open is judged and recorded, its uses never; with `write` it writes
    /// whole files and makes folders under it. Done: the lease, the caller's to dispose. Its end is told the consumer `tell` names, or the caller.</summary>
    public Task<CallResult<ILease>> OpenLeaseAsync(string folder, DateTimeOffset deadline, bool write = false, long? tell = null, CancellationToken cancel = default) =>
        Beside<ILease, ILease>(File(HalProtocol.OpenLease, folder, (HalProtocol.AttrNames.Write, write ? Value.Of("true") : null), (HalProtocol.AttrNames.Tell, Of(tell))),
            deadline, null, cancel, (_, lease) => lease);

    /// <summary>The folder's changes, at most `most` waiting untaken before one rescan. Done: the watch, the caller's to dispose. Its end is told the
    /// consumer `tell` names, or the caller.</summary>
    public Task<CallResult<FolderWatch>> WatchAsync(string folder, int most, DateTimeOffset deadline, long? tell = null, CancellationToken cancel = default) =>
        Beside<FolderWatch, FolderWatch>(File(HalProtocol.OpenWatch, folder, (HalProtocol.AttrNames.Most, Value.Of(most)), (HalProtocol.AttrNames.Tell, Of(tell))),
            deadline, null, cancel, (_, watch) => watch);

    async Task<CallResult> Plain(Message act, DateTimeOffset deadline, DateTimeOffset? due, IDisposable? beside, CancellationToken cancel) =>
        await Call<object>(act, deadline, due, beside, cancel).ConfigureAwait(false);

    async Task<CallResult<T>> Call<T>(Message act, DateTimeOffset deadline, DateTimeOffset? due, IDisposable? beside, CancellationToken cancel,
        Func<string, T?>? body = null) where T : class
    {
        var answer = await Ask(act, deadline, due, beside, cancel).ConfigureAwait(false);
        answer.Attachment?.Dispose();
        return Read(answer, body);
    }

    /// <summary>A call whose done brings what came beside its reply, read with its body; a done bringing none ends the call as Other, and what came beside
    /// any other answer is disposed.</summary>
    async Task<CallResult<T>> Beside<T, TBeside>(Message act, DateTimeOffset deadline, DateTimeOffset? due, CancellationToken cancel,
        Func<string, TBeside, T?> read, long? forReceipt = null) where T : class where TBeside : class, IDisposable
    {
        var answer = await Ask(act, deadline, due, null, cancel, forReceipt).ConfigureAwait(false);
        var result = Read(answer, body => answer.Attachment is TBeside beside ? read(body, beside) : null);
        if (result.Value is not null) return result;
        answer.Attachment?.Dispose();
        return result.Done ? new(Fault.Other, $"the reply carries no {typeof(TBeside).Name} beside it") : result;
    }

    Task<Answer> Ask(Message act, DateTimeOffset deadline, DateTimeOffset? due, IDisposable? beside, CancellationToken cancel, long? forReceipt = null) =>
        handle.CallAsync(act with { Request = true, Deadline = deadline, Due = due }, beside, cancel, forReceipt);

    static Message File(string kind, string path, params (string Name, Value? Value)[] more) => Act(kind, path, [(HalProtocol.AttrNames.Path, Value.Of(path)), .. more]);

    static Message On(string kind, string named, string name, IEnumerable<(string Name, Value? Value)>? more = null) =>
        Act(kind, name, [(named, Value.Of(name)), .. more ?? []]);

    /// <summary>An act of Hal's kinds on its subject, a broadcast, with the attributes given (none for one that is absent).</summary>
    static Message Act(string kind, string subject, IEnumerable<(string Name, Value? Value)> given) => new(kind, subject)
    {
        Attrs = given.Aggregate(Attrs.None, (attrs, a) => a.Value is null ? attrs : attrs.With(a.Name, a.Value)),
    };

    static (string, Value?)[] Capped(GroupCaps caps) =>
        [(HalProtocol.AttrNames.MemoryNotice, Of(caps.MemoryNotice)), (HalProtocol.AttrNames.Processors, Of(caps.Processors)), (HalProtocol.AttrNames.Processes, Of(caps.Processes))];

    static Value? Of(string? text) => text is null ? null : Value.Of(text);

    static Value? Of(double? number) => number is { } n ? Value.Of(n) : null;

    /// <summary>The service's reply, its only answer, or the kernel's word: a reply the client cannot read ends the call as Other.</summary>
    static CallResult<T> Read<T>(Answer answer, Func<string, T?>? body) where T : class
    {
        if (answer.Reply?.Message is not { } m)
            return new(answer.Word switch
            {
                Kinds.Refused => Fault.Refused, Kinds.TimedOut => Fault.TimedOut, Kinds.Interrupted => Fault.Interrupted, _ => Fault.Ended,
            }, answer.Reason ?? answer.Word ?? "");
        if (m.Kind == HalProtocol.Fault)
            return new(Enum.GetValues<Fault>().FirstOrDefault(f => f < Fault.Refused && f.ToString() == (m.Attrs[HalProtocol.AttrNames.Fault] as Value.Text)?.V, Fault.Other),
                m.Text ?? "");
        if (m.Kind != HalProtocol.Done) return new(Fault.Other, $"Hal answered {m.Kind}");
        try { return new(null, Value: body?.Invoke(m.Body)); }
        catch (JsonException e) { return new(Fault.Other, e.Message); }
    }
}
