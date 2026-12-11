using System.Text.Json;
using Daoris.Kernel;

namespace Daoris.Machine;

/// <summary>A service's calls to the machine, sent from its own seat, each with its caller's deadline and, to send an act again after Busy, the time
/// it is sent no earlier than. A call returns the port's answer, or what the kernel said first. The service's loop hands every delivery to
/// <see cref="TakeAsync"/>, which takes the answers and notices about its calls and leaves the rest to the service. A call is known by the seq its send
/// was given: the port's reply names it (`ReplyTo`, which only the act's holder may send), a notice of the kernel's names it as its cause.</summary>
public sealed class MachineClient(Seat seat)
{
    readonly Lock gate = new();
    readonly Dictionary<long, TaskCompletionSource<CallResult>> calls = [];
    readonly HashSet<Task> sending = [];

    public Task<CallResult> StatAsync(string path, DateTimeOffset deadline, DateTimeOffset? notBefore = null) =>
        Call(MachineKinds.Stat, path, Attrs.None, deadline, notBefore);

    /// <summary>The content travels beside the act, never in the record: from the send on it is the port's, or the kernel's to dispose.</summary>
    public Task<CallResult> WriteWholeAsync(string path, Stream content, DateTimeOffset deadline, DateTimeOffset? notBefore = null) =>
        Call(MachineKinds.Write, path, Attrs.None, deadline, notBefore, content);

    public Task<CallResult> CreateFolderAsync(string path, DateTimeOffset deadline, DateTimeOffset? notBefore = null) =>
        Call(MachineKinds.Folder, path, Attrs.None, deadline, notBefore);

    public Task<CallResult> MoveAsync(string path, string target, DateTimeOffset deadline, DateTimeOffset? notBefore = null) =>
        Call(MachineKinds.Move, path, Attrs.None.With(MachineKinds.Target, target), deadline, notBefore);

    public Task<CallResult> DeleteAsync(string path, DateTimeOffset deadline, DateTimeOffset? notBefore = null) =>
        Call(MachineKinds.Delete, path, Attrs.None, deadline, notBefore);

    /// <summary>Takes and settles an answer to one of its calls, or a notice of the kernel's about one; false for anything else. A call is known once its
    /// send is answered, and the kernel answers its senders before it hands out what they caused: what names a call not known yet waits for the sends in
    /// flight.</summary>
    public async Task<bool> TakeAsync(Delivery d)
    {
        var m = d.Message.Message;
        if (About(m) is not { } seq) return false;
        Task[] inFlight;
        lock (gate) inFlight = calls.ContainsKey(seq) ? [] : [.. sending];
        await Task.WhenAll(inFlight).ConfigureAwait(false);
        if (!Settle(seq, m)) return false;
        await seat.Done(d).ConfigureAwait(false);
        return true;
    }

    async Task<CallResult> Call(string kind, string path, Attrs attrs, DateTimeOffset deadline, DateTimeOffset? notBefore, IDisposable? content = null)
    {
        var act = new Message(kind, MachineKinds.Address, path)
        {
            Attrs = attrs.With(MachineKinds.Path, path), Request = true, Deadline = deadline, NotBefore = notBefore,
        };
        var waiting = new TaskCompletionSource<CallResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var known = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (gate) sending.Add(known.Task);
        try
        {
            var sent = await seat.SendAsync(act, content).ConfigureAwait(false);
            if (sent.Verdict is Verdict.Denied or Verdict.NoAddress) return new CallResult(Fault.Refused, sent.Reason ?? "");
            lock (gate) calls[sent.Seq] = waiting;
        }
        finally
        {
            lock (gate) sending.Remove(known.Task);
            known.SetResult();
        }
        return await waiting.Task.ConfigureAwait(false);
    }

    static long? About(Message m) => m.ReplyTo ?? (m.Kind is Kinds.Refused or Kinds.TimedOut or Kinds.Ended or Kinds.Released ? m.Cause : null);

    /// <summary>Whether the message is about a known call: a reply or a notice that ends it completes it; a release only settles.</summary>
    bool Settle(long seq, Message m)
    {
        TaskCompletionSource<CallResult>? waiting;
        lock (gate)
        {
            if (!calls.TryGetValue(seq, out waiting)) return false;
            if (m.ReplyTo is null && m.Kind == Kinds.Released) return true;
            calls.Remove(seq);
        }
        waiting.SetResult(m.ReplyTo is not null ? Read(m) : new CallResult(m.Kind switch
        {
            Kinds.Refused => Fault.Refused, Kinds.TimedOut => Fault.TimedOut, _ => Fault.Ended,
        }, m.Kind));
        return true;
    }

    /// <summary>The port's reply, its only answer: one the client cannot read ends the call as Other.</summary>
    static CallResult Read(Message m)
    {
        if (m.Kind == MachineKinds.Fault)
            return new CallResult(Enum.GetValues<Fault>().FirstOrDefault(f => f <= Fault.Other && f.ToString() == (m.Attrs[MachineKinds.FaultKind] as Value.Text)?.V, Fault.Other),
                m.Text ?? "");
        if (m.Kind != MachineKinds.Done) return new CallResult(Fault.Other, $"the machine answered {m.Kind}");
        try { return new CallResult(null, Entry: m.Body.Length > 0 ? FileEntry.FromJson(m.Body) : null); }
        catch (JsonException e) { return new CallResult(Fault.Other, e.Message); }
    }
}
