using System.Text.Json;
using Daoris.Kernel;

namespace Daoris.Hal.Protocol;

/// <summary>A caller's calls to the Hal service, each one call of its own seat (<see cref="Seat.CallAsync"/>), with its caller's deadline and, to send an
/// act again after Busy or AtCap, the time it is sent no earlier than. A call returns the service's answer, or what the kernel said first; its token takes the
/// act back. The kernel matches the answer, so a caller needs no loop. An act on a group or a tree names it and its owner, the principal that opened or
/// started it; one in no group names neither.</summary>
public sealed class HalClient(Seat seat)
{
    public Task<CallResult<FileEntry>> StatAsync(string path, DateTimeOffset deadline, DateTimeOffset? notBefore = null, CancellationToken cancel = default) =>
        Call(File(HalProtocol.Stat, path), deadline, notBefore, null, cancel, body => body.Length > 0 ? HalProtocol.FromBody<FileEntry>(body) : null);

    /// <summary>The content travels beside the act, never in the record: from the send on it is the Hal service's, or the kernel's to dispose.</summary>
    public Task<CallResult> WriteWholeAsync(string path, Stream content, DateTimeOffset deadline, DateTimeOffset? notBefore = null, CancellationToken cancel = default) =>
        Plain(File(HalProtocol.Write, path), deadline, notBefore, content, cancel);

    public Task<CallResult> CreateFolderAsync(string path, DateTimeOffset deadline, DateTimeOffset? notBefore = null, CancellationToken cancel = default) =>
        Plain(File(HalProtocol.Folder, path), deadline, notBefore, null, cancel);

    public Task<CallResult> MoveAsync(string path, string target, DateTimeOffset deadline, DateTimeOffset? notBefore = null, CancellationToken cancel = default) =>
        Plain(File(HalProtocol.Move, path, (HalProtocol.Target, Value.Of(target))), deadline, notBefore, null, cancel);

    public Task<CallResult> DeleteAsync(string path, DateTimeOffset deadline, bool recursive = false, DateTimeOffset? notBefore = null, CancellationToken cancel = default) =>
        Plain(File(HalProtocol.Delete, path, (HalProtocol.Recursive, recursive ? Value.Of("true") : null)), deadline, notBefore, null, cancel);

    /// <summary>A group in the group named, or in the machine's place, held to the caps given; a cap it reaches is told to `tell`, or the caller's box.</summary>
    public Task<CallResult<GroupOpened>> OpenGroupAsync(DateTimeOffset deadline, string? within = null, long? owner = null, GroupCaps? caps = null,
        string? tell = null, CancellationToken cancel = default) =>
        Call(Act(HalProtocol.OpenGroup, within ?? HalProtocol.Address,
            [(HalProtocol.In, Of(within)), (HalProtocol.Owner, Of(owner)), (HalProtocol.Tell, Of(tell)), .. Capped(caps ?? new())]),
            deadline, null, null, cancel, HalProtocol.FromBody<GroupOpened>);

    /// <summary>The group's caps from now on, the whole set in place of the last.</summary>
    public Task<CallResult<GroupCaps>> CapGroupAsync(string group, long owner, GroupCaps caps, DateTimeOffset deadline, CancellationToken cancel = default) =>
        Call(On(HalProtocol.CapGroup, HalProtocol.Group, group, owner, Capped(caps)), deadline, null, null, cancel, HalProtocol.FromBody<GroupCaps>);

    /// <summary>Asks every program in the group and in its groups to stop.</summary>
    public Task<CallResult> StopGroupAsync(string group, long owner, DateTimeOffset deadline, CancellationToken cancel = default) =>
        Plain(On(HalProtocol.StopGroup, HalProtocol.Group, group, owner), deadline, null, null, cancel);

    /// <summary>Ends every program in the group and in its groups; the group goes on.</summary>
    public Task<CallResult> KillGroupAsync(string group, long owner, DateTimeOffset deadline, CancellationToken cancel = default) =>
        Plain(On(HalProtocol.KillGroup, HalProtocol.Group, group, owner), deadline, null, null, cancel);

    /// <summary>Ends the group, its groups and every program in them, answered once all have ended.</summary>
    public Task<CallResult> EndGroupAsync(string group, long owner, DateTimeOffset deadline, CancellationToken cancel = default) =>
        Plain(On(HalProtocol.EndGroup, HalProtocol.Group, group, owner), deadline, null, null, cancel);

    /// <summary>Starts the program at a path (in its one printed form, as `cwd`) in the group named, or in the machine's place: Hal searches for none. Its
    /// environment travels beside the act, never in the record, the act naming its variables; a sealed variable's envelope travels there too, from the send
    /// on the Hal service's or the kernel's to dispose, the act naming its label and the variable it goes into. Done: the tree's name, the process id and the
    /// program's streams, the caller's to dispose, which lets the program go. Its end is told to `tell`, or the caller's box.</summary>
    public Task<CallResult<ProgramStarted>> StartAsync(string program, IReadOnlyList<string> args, string cwd, IReadOnlyDictionary<string, string> environment,
        DateTimeOffset deadline, string? group = null, long? owner = null, string? tell = null, DateTimeOffset? notBefore = null,
        IReadOnlyDictionary<string, (string Label, Confidential Envelope)>? sealedVariables = null, CancellationToken cancel = default)
    {
        var sealedAs = (sealedVariables ?? new Dictionary<string, (string, Confidential)>()).OrderBy(v => v.Key, StringComparer.Ordinal).ToList();
        var given = new ProgramEnvironment(environment, sealedAs.ToDictionary(v => v.Key, v => v.Value.Envelope));
        var act = Act(HalProtocol.Start, program, [
            (HalProtocol.Program, Value.Of(program)), (HalProtocol.Args, Value.List(args)), (HalProtocol.Cwd, Value.Of(cwd)),
            (HalProtocol.Env, Value.List(given.Values.Keys.Concat(given.Sealed.Keys).Order(StringComparer.Ordinal))),
            (HalProtocol.Sealed, sealedAs.Count > 0 ? Value.List(sealedAs.Select(v => v.Value.Label)) : null),
            .. sealedAs.Select(v => (HalProtocol.SealedAs(v.Value.Label), (Value?)Value.Of(v.Key))),
            (HalProtocol.Group, Of(group)), (HalProtocol.Owner, Of(owner)), (HalProtocol.Tell, Of(tell)),
        ]);
        return Beside<ProgramStarted, ProgramStreams>(act, deadline, notBefore, given, cancel,
            (body, streams) => HalProtocol.FromBody<ProgramStarted>(body) is { } started ? started with { Streams = streams } : null);
    }

    /// <summary>Seals the value under its label, the label sealed in with it. The value travels beside the act, from the send on the Hal service's or the
    /// kernel's to dispose. Done: the envelope, the caller's to dispose.</summary>
    public Task<CallResult<Confidential>> SealAsync(string label, Confidential plain, DateTimeOffset deadline, CancellationToken cancel = default) =>
        Beside<Confidential, Confidential>(Labelled(HalProtocol.Seal, label), deadline, null, plain, cancel, (_, envelope) => envelope);

    /// <summary>Opens an envelope sealed under the label (one sealed under another is Damaged); it travels as a seal's value does. Done: the value, the
    /// caller's to dispose.</summary>
    public Task<CallResult<Confidential>> OpenAsync(string label, Confidential envelope, DateTimeOffset deadline, CancellationToken cancel = default) =>
        Beside<Confidential, Confidential>(Labelled(HalProtocol.Open, label), deadline, null, envelope, cancel, (_, value) => value);

    /// <summary>Asks the program and all it started to stop; killing it after, at the grace it chooses, is the caller's.</summary>
    public Task<CallResult> StopAsync(string tree, long owner, DateTimeOffset deadline, CancellationToken cancel = default) =>
        Plain(On(HalProtocol.StopTree, HalProtocol.Tree, tree, owner), deadline, null, null, cancel);

    public Task<CallResult> KillAsync(string tree, long owner, DateTimeOffset deadline, CancellationToken cancel = default) =>
        Plain(On(HalProtocol.KillTree, HalProtocol.Tree, tree, owner), deadline, null, null, cancel);

    /// <summary>What the platform needs in every program's environment, for the caller to copy into its starts: the service adds nothing the gate did not read.</summary>
    public Task<CallResult<IReadOnlyDictionary<string, string>>> EnvironmentAsync(DateTimeOffset deadline, CancellationToken cancel = default) =>
        Call<IReadOnlyDictionary<string, string>>(Act(HalProtocol.Environment, HalProtocol.Address, []), deadline, null, null, cancel,
            HalProtocol.FromBody<Dictionary<string, string>>);

    async Task<CallResult> Plain(Message act, DateTimeOffset deadline, DateTimeOffset? notBefore, IDisposable? beside, CancellationToken cancel) =>
        await Call<object>(act, deadline, notBefore, beside, cancel).ConfigureAwait(false);

    async Task<CallResult<T>> Call<T>(Message act, DateTimeOffset deadline, DateTimeOffset? notBefore, IDisposable? beside, CancellationToken cancel,
        Func<string, T?>? body = null) where T : class
    {
        var answer = await Ask(act, deadline, notBefore, beside, cancel).ConfigureAwait(false);
        answer.Attachment?.Dispose();
        return Read(answer, body);
    }

    /// <summary>A call whose done brings what came beside its reply, read with its body; a done bringing none ends the call as Other, and what came beside
    /// any other answer is disposed.</summary>
    async Task<CallResult<T>> Beside<T, TBeside>(Message act, DateTimeOffset deadline, DateTimeOffset? notBefore, IDisposable given, CancellationToken cancel,
        Func<string, TBeside, T?> read) where T : class where TBeside : class, IDisposable
    {
        var answer = await Ask(act, deadline, notBefore, given, cancel).ConfigureAwait(false);
        var result = Read(answer, body => answer.Attachment is TBeside beside ? read(body, beside) : null);
        if (result.Value is not null) return result;
        answer.Attachment?.Dispose();
        return result.Done ? new(Fault.Other, $"the reply carries no {typeof(TBeside).Name} beside it") : result;
    }

    Task<Answer> Ask(Message act, DateTimeOffset deadline, DateTimeOffset? notBefore, IDisposable? beside, CancellationToken cancel) =>
        seat.CallAsync(act with { Request = true, Deadline = deadline, NotBefore = notBefore }, beside, cancel);

    static Message File(string kind, string path, params (string Name, Value? Value)[] more) => Act(kind, path, [(HalProtocol.Path, Value.Of(path)), .. more]);

    static Message Labelled(string kind, string label) => Act(kind, label, [(HalProtocol.Label, Value.Of(label))]);

    static Message On(string kind, string named, string name, long owner, IEnumerable<(string Name, Value? Value)>? more = null) =>
        Act(kind, name, [(named, Value.Of(name)), (HalProtocol.Owner, Value.Of(owner)), .. more ?? []]);

    /// <summary>An act to `hal` about its subject, with the attributes given (none for one that is absent).</summary>
    static Message Act(string kind, string subject, IEnumerable<(string Name, Value? Value)> given) => new(kind, HalProtocol.Address, subject)
    {
        Attrs = given.Aggregate(Attrs.None, (attrs, a) => a.Value is null ? attrs : attrs.With(a.Name, a.Value)),
    };

    static (string, Value?)[] Capped(GroupCaps caps) =>
        [(HalProtocol.MemoryNotice, Of(caps.MemoryNotice)), (HalProtocol.Processors, Of(caps.Processors)), (HalProtocol.Processes, Of(caps.Processes))];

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
            return new(Enum.GetValues<Fault>().FirstOrDefault(f => f < Fault.Refused && f.ToString() == (m.Attrs[HalProtocol.FaultKind] as Value.Text)?.V, Fault.Other),
                m.Text ?? "");
        if (m.Kind != HalProtocol.Done) return new(Fault.Other, $"Hal answered {m.Kind}");
        try { return new(null, Value: body?.Invoke(m.Body)); }
        catch (JsonException e) { return new(Fault.Other, e.Message); }
    }
}
