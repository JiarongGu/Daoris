using System.Text.Json;
using Daoris.Kernel;

namespace Daoris.Hal.Protocol;

/// <summary>A caller's calls to the Hal service, each one call of its own seat (<see cref="Seat.CallAsync"/>), with its caller's deadline and, to send an
/// act again after Busy, the time it is sent no earlier than. A call returns the service's answer, or what the kernel said first; its token takes the act
/// back. The kernel matches the answer, so a caller needs no loop.</summary>
public sealed class HalClient(Seat seat)
{
    public Task<CallResult> StatAsync(string path, DateTimeOffset deadline, DateTimeOffset? notBefore = null, CancellationToken cancel = default) =>
        Call(HalProtocol.Stat, path, Attrs.None, deadline, notBefore, null, cancel);

    /// <summary>The content travels beside the act, never in the record: from the send on it is the Hal service's, or the kernel's to dispose.</summary>
    public Task<CallResult> WriteWholeAsync(string path, Stream content, DateTimeOffset deadline, DateTimeOffset? notBefore = null, CancellationToken cancel = default) =>
        Call(HalProtocol.Write, path, Attrs.None, deadline, notBefore, content, cancel);

    public Task<CallResult> CreateFolderAsync(string path, DateTimeOffset deadline, DateTimeOffset? notBefore = null, CancellationToken cancel = default) =>
        Call(HalProtocol.Folder, path, Attrs.None, deadline, notBefore, null, cancel);

    public Task<CallResult> MoveAsync(string path, string target, DateTimeOffset deadline, DateTimeOffset? notBefore = null, CancellationToken cancel = default) =>
        Call(HalProtocol.Move, path, Attrs.None.With(HalProtocol.Target, target), deadline, notBefore, null, cancel);

    public Task<CallResult> DeleteAsync(string path, DateTimeOffset deadline, bool tree = false, DateTimeOffset? notBefore = null, CancellationToken cancel = default) =>
        Call(HalProtocol.Delete, path, tree ? Attrs.None.With(HalProtocol.Tree, "true") : Attrs.None, deadline, notBefore, null, cancel);

    async Task<CallResult> Call(string kind, string path, Attrs attrs, DateTimeOffset deadline, DateTimeOffset? notBefore, IDisposable? content, CancellationToken cancel)
    {
        var act = new Message(kind, HalProtocol.Address, path)
        {
            Attrs = attrs.With(HalProtocol.Path, path), Request = true, Deadline = deadline, NotBefore = notBefore,
        };
        return Read(await seat.CallAsync(act, content, cancel).ConfigureAwait(false));
    }

    /// <summary>The service's reply, its only answer, or the kernel's word: a reply the client cannot read ends the call as Other.</summary>
    static CallResult Read(Answer answer)
    {
        answer.Attachment?.Dispose();
        if (answer.Reply?.Message is not { } m)
            return new CallResult(answer.Word switch
            {
                Kinds.Refused => Fault.Refused, Kinds.TimedOut => Fault.TimedOut, Kinds.Interrupted => Fault.Interrupted, _ => Fault.Ended,
            }, answer.Reason ?? answer.Word ?? "");
        if (m.Kind == HalProtocol.Fault)
            return new CallResult(Enum.GetValues<Fault>().FirstOrDefault(f => f <= Fault.Other && f.ToString() == (m.Attrs[HalProtocol.FaultKind] as Value.Text)?.V, Fault.Other),
                m.Text ?? "");
        if (m.Kind != HalProtocol.Done) return new CallResult(Fault.Other, $"Hal answered {m.Kind}");
        try { return new CallResult(null, Entry: m.Body.Length > 0 ? FileEntry.FromJson(m.Body) : null); }
        catch (JsonException e) { return new CallResult(Fault.Other, e.Message); }
    }
}
