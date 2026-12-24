using System.Text.Json;
using Daoris.Kernel;

namespace Daoris.Hal.Protocol;

/// <summary>A caller's calls to the Hal service, each one call of its own handle (<see cref="Handle.CallAsync"/>), with its deadline, the time by which the
/// service must take the act. A call returns the service's answer, or what the kernel said first; its token withdraws the act. The kernel matches the
/// answer, so a caller needs no loop.</summary>
public sealed class HalClient(Handle handle)
{
    public Task<CallResult<FileEntry>> StatAsync(string path, DateTimeOffset deadline, CancellationToken cancel = default) =>
        Call(File(HalProtocol.Stat, path), deadline, cancel, body => body.Length > 0 ? HalProtocol.FromBody<FileEntry>(body) : null);

    public Task<CallResult> CreateFolderAsync(string path, DateTimeOffset deadline, CancellationToken cancel = default) =>
        Plain(File(HalProtocol.Folder, path), deadline, cancel);

    /// <summary>A folder at a free place that leads to another one. Other: this system, or the volume, keeps none.</summary>
    public Task<CallResult> LinkFolderAsync(string path, string folder, DateTimeOffset deadline, CancellationToken cancel = default) =>
        Plain(File(HalProtocol.Link, path, (HalProtocol.AttrNames.Target, Value.Of(folder))), deadline, cancel);

    public Task<CallResult> MoveAsync(string path, string target, DateTimeOffset deadline, CancellationToken cancel = default) =>
        Plain(File(HalProtocol.Move, path, (HalProtocol.AttrNames.Target, Value.Of(target))), deadline, cancel);

    /// <summary>With a directory identity, delete that tree in one pass. The caller decides when a retry is safe.</summary>
    public Task<CallResult> DeleteAsync(string path, DateTimeOffset deadline, bool recursive = false, CancellationToken cancel = default, string? identity = null) =>
        Plain(File(HalProtocol.Delete, path, (HalProtocol.AttrNames.Recursive, recursive ? Value.Of("true") : null),
            (HalProtocol.AttrNames.Identity, Of(identity))), deadline, cancel);

    /// <summary>Open once in this Hal, under a name with no '/' and no leading '~'.</summary>
    public Task<CallResult> OpenGroupAsync(string group, DateTimeOffset deadline, CancellationToken cancel = default) =>
        Plain(On(HalProtocol.OpenGroup, group), deadline, cancel);

    /// <summary>Only a platform without a load port answers done without a reading.</summary>
    public Task<CallResult<MachineReading>> LoadAsync(IEnumerable<string> groups, DateTimeOffset deadline, CancellationToken cancel = default) =>
        Perhaps<MachineReading>(Act(HalProtocol.Load, HalProtocol.Machine, []), deadline, cancel, new LoadGroups([.. groups]));

    /// <summary>End every program in the group, each given its grace first, prove the group gone, bar its name and return its final reading. An absent
    /// group gives no reading.</summary>
    public Task<CallResult<GroupUsage>> EndGroupAsync(string group, DateTimeOffset deadline, CancellationToken cancel = default) =>
        Call<GroupUsage>(On(HalProtocol.EndGroup, group), deadline, cancel, HalProtocol.FromBody<GroupUsage>);

    /// <summary>Starts the program, as the platform takes it (a bare name found on the environment's PATH, or a path in the system's spelling), in the
    /// group named, or alone. Its environment travels in the act as its arguments do, each variable as `NAME=value`. Done: the tree's name, the process id
    /// and the program's streams, the caller's to dispose, which lets the program go. However it is ended (its group's end, its streams let go, its
    /// starter's end or Daoris's own), it is given <paramref name="grace"/> first. Its end is told the consumer `tell` names, or the caller.
    /// The end carries the caller's tag when supplied, so even an immediate exit can be matched inside a shared group.
    /// A variable whose name holds `=` would arrive as another variable: it is Unrepresentable, and nothing is sent.
    /// With a <paramref name="site"/> the program, its folder, arguments and environment are all in that site's own spelling (<see cref="SitePaths"/>).</summary>
    public Task<CallResult<ProgramStarted>> StartAsync(string program, IReadOnlyList<string> args, string cwd, IReadOnlyDictionary<string, string> environment,
        ProgramGrace grace, DateTimeOffset deadline, string? group = null, long? tell = null, CancellationToken cancel = default, long? forReceipt = null, string? tag = null,
        string? site = null)
    {
        if (environment.Keys.FirstOrDefault(name => name.Contains('=')) is { } split)
            return Task.FromResult(new CallResult<ProgramStarted>(Fault.Unrepresentable, $"the variable name '{split}' holds '=' and cannot be carried"));
        var act = Act(HalProtocol.Start, program, [
            (HalProtocol.AttrNames.Program, Value.Of(program)), (HalProtocol.AttrNames.Args, Value.List(args)), (HalProtocol.AttrNames.Cwd, Value.Of(cwd)),
            (HalProtocol.AttrNames.Env, Value.List(environment.OrderBy(v => v.Key, StringComparer.Ordinal).Select(v => $"{v.Key}={v.Value}"))),
            (HalProtocol.AttrNames.AfterInput, Of(grace.AfterInput.TotalMilliseconds)), (HalProtocol.AttrNames.AfterAsk, Of(grace.AfterAsk.TotalMilliseconds)),
            (HalProtocol.AttrNames.Group, Of(group)), (HalProtocol.AttrNames.Tell, Of(tell)), (HalProtocol.AttrNames.Tag, Of(tag)),
            (HalProtocol.AttrNames.Site, Of(site)),
        ]);
        return Beside<ProgramStarted, ProgramStreams>(act, deadline, cancel,
            (body, streams) => HalProtocol.FromBody<ProgramStarted>(body) is { } started ? started with { Streams = streams } : null, forReceipt);
    }

    /// <summary>What the person's own programs are started with now and how the platform names variables, for the caller to build its starts over
    /// (<see cref="ProgramEnvironment.Start"/>): the service adds nothing the gate did not read. Of a <paramref name="site"/>, what its owner's own shell
    /// gives a program there, with how it names Daoris's folders. That can start the site, and is kept until it is asked for <paramref name="again"/>.</summary>
    public Task<CallResult<ProgramEnvironment>> EnvironmentAsync(DateTimeOffset deadline, CancellationToken cancel = default, string? site = null, bool again = false) =>
        Call(Act(HalProtocol.Environment, HalProtocol.Machine, [(HalProtocol.AttrNames.Site, Of(site)), (HalProtocol.AttrNames.Again, again ? Value.Of("true") : null)]),
            deadline, cancel, HalProtocol.FromBody<ProgramEnvironment>);

    /// <summary>The systems a start can name. Asking starts none of them.</summary>
    public Task<CallResult<ProgramSites>> SitesAsync(DateTimeOffset deadline, CancellationToken cancel = default) =>
        Call(Act(HalProtocol.Sites, HalProtocol.Machine, []), deadline, cancel, HalProtocol.FromBody<ProgramSites>);

    /// <summary>A service's own lease on the folder, which need not be there yet: its open is judged and recorded, its uses never; with `write` it writes
    /// whole files, makes folders and holds files under it. Done: the lease, the caller's to dispose. Its end is told the caller.</summary>
    public Task<CallResult<ILease>> OpenLeaseAsync(string folder, DateTimeOffset deadline, bool write = false, CancellationToken cancel = default) =>
        Beside<ILease, ILease>(File(HalProtocol.OpenLease, folder, (HalProtocol.AttrNames.Write, write ? Value.Of("true") : null)),
            deadline, cancel, (_, lease) => lease);

    /// <summary>A service's own lease on the Git repository whose `.git` is in this very folder; with `write` it adds objects to it. Done without a lease where
    /// the platform reads none, or this one not as Git does: the reason is in the reply, and Git is the one to ask.</summary>
    public Task<CallResult<IRepositoryLease>> OpenRepositoryAsync(string folder, DateTimeOffset deadline, bool write = false, CancellationToken cancel = default) =>
        Perhaps<IRepositoryLease>(File(HalProtocol.OpenRepository, folder, (HalProtocol.AttrNames.Write, write ? Value.Of("true") : null)), deadline, cancel);

    /// <summary>The folder's changes, at most `most` waiting untaken before one rescan. Done: the watch, the caller's to dispose. Its end is told the
    /// caller.</summary>
    public Task<CallResult<FolderWatch>> WatchAsync(string folder, int most, DateTimeOffset deadline, CancellationToken cancel = default) =>
        Beside<FolderWatch, FolderWatch>(File(HalProtocol.OpenWatch, folder, (HalProtocol.AttrNames.Most, Value.Of(most))),
            deadline, cancel, (_, watch) => watch);

    async Task<CallResult> Plain(Message act, DateTimeOffset deadline, CancellationToken cancel) =>
        await Call<object>(act, deadline, cancel).ConfigureAwait(false);

    async Task<CallResult<T>> Call<T>(Message act, DateTimeOffset deadline, CancellationToken cancel, Func<string, T?>? body = null) where T : class
    {
        var answer = await Ask(act, deadline, null, cancel).ConfigureAwait(false);
        answer.Attachment?.Dispose();
        return Read(answer, body);
    }

    /// <summary>A call whose done brings what came beside its reply, read with its body; a done bringing none ends the call as Other, and what came beside
    /// any other answer is disposed.</summary>
    async Task<CallResult<T>> Beside<T, TBeside>(Message act, DateTimeOffset deadline, CancellationToken cancel,
        Func<string, TBeside, T?> read, long? forReceipt = null) where T : class where TBeside : class, IDisposable
    {
        var answer = await Ask(act, deadline, null, cancel, forReceipt).ConfigureAwait(false);
        var result = Read(answer, body => answer.Attachment is TBeside beside ? read(body, beside) : null);
        if (result.Value is not null) return result;
        answer.Attachment?.Dispose();
        return result.Done ? new(Fault.Other, $"the reply carries no {typeof(TBeside).Name} beside it") : result;
    }

    /// <summary>A call whose done can bring nothing. What came beside any other answer, or is of another kind, is disposed.</summary>
    async Task<CallResult<T>> Perhaps<T>(Message act, DateTimeOffset deadline, CancellationToken cancel, IDisposable? beside = null) where T : class, IDisposable
    {
        var answer = await Ask(act, deadline, beside, cancel).ConfigureAwait(false);
        var result = Read(answer, _ => answer.Attachment as T);
        if (result.Value is not null || answer.Attachment is null) return result;
        answer.Attachment.Dispose();
        return result.Done ? new(Fault.Other, $"the reply carries something other than {typeof(T).Name} beside it") : result;
    }

    Task<Answer> Ask(Message act, DateTimeOffset deadline, IDisposable? beside, CancellationToken cancel, long? forReceipt = null) =>
        handle.CallAsync(act with { Request = true, Deadline = deadline }, beside, cancel, forReceipt);

    static Message File(string kind, string path, params (string Name, Value? Value)[] more) => Act(kind, path, [(HalProtocol.AttrNames.Path, Value.Of(path)), .. more]);

    static Message On(string kind, string group) => Act(kind, group, [(HalProtocol.AttrNames.Group, Value.Of(group))]);

    /// <summary>An act of Hal's kinds on its subject, a broadcast, with the attributes given (none for one that is absent).</summary>
    static Message Act(string kind, string subject, IEnumerable<(string Name, Value? Value)> given) => new(kind, subject)
    {
        Attrs = given.Aggregate(Attrs.None, (attrs, a) => a.Value is null ? attrs : attrs.With(a.Name, a.Value)),
    };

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
