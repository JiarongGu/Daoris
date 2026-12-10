using Daoris.Kernel;

namespace Daoris.Machine;

/// <summary>A service's calls to the machine, sent from its own seat, each with its caller's deadline and, to send an act again after Busy, the time
/// it is sent no earlier than. A call returns the port's answer, or what the kernel said first. The service's loop hands every delivery to
/// <see cref="Take"/>, which keeps the replies and notices about its calls and leaves the rest to the service.</summary>
public sealed class Machine(Seat seat)
{
    readonly Lock gate = new();
    readonly Dictionary<long, TaskCompletionSource<Result>> calls = [];
    readonly Dictionary<long, Result> early = [];

    public Task<Result> StatAsync(string path, DateTimeOffset deadline, DateTimeOffset? notBefore = null) =>
        Call(MachineKinds.Stat, path, Attrs.None, deadline, notBefore);

    /// <summary>The content travels beside the act, never in the record: from the send on it is the port's, or the kernel's to dispose.</summary>
    public Task<Result> WriteWholeAsync(string path, Stream content, DateTimeOffset deadline, DateTimeOffset? notBefore = null) =>
        Call(MachineKinds.Write, path, Attrs.None, deadline, notBefore, content);

    public Task<Result> CreateFolderAsync(string path, DateTimeOffset deadline, DateTimeOffset? notBefore = null) =>
        Call(MachineKinds.Folder, path, Attrs.None, deadline, notBefore);

    public Task<Result> MoveAsync(string path, string to, DateTimeOffset deadline, DateTimeOffset? notBefore = null) =>
        Call(MachineKinds.Move, path, Attrs.None.With("to", to), deadline, notBefore);

    public Task<Result> DeleteAsync(string path, DateTimeOffset deadline, DateTimeOffset? notBefore = null) =>
        Call(MachineKinds.Delete, path, Attrs.None, deadline, notBefore);

    /// <summary>Takes and settles a reply to a call (kept, where it comes before its call's send returns) and a notice of the kernel's about a call;
    /// false for anything else.</summary>
    public bool Take(Delivery d)
    {
        var m = d.Message.Message;
        if (m.Kind is MachineKinds.Done or MachineKinds.Fault && m.ReplyTo is { } call) Answer(call, Read(m));
        else if (m.Cause is not { } cause || !Told(cause, m.Kind)) return false;
        _ = seat.Done(d);
        return true;
    }

    async Task<Result> Call(string kind, string path, Attrs attrs, DateTimeOffset deadline, DateTimeOffset? notBefore, IDisposable? content = null)
    {
        var act = new Message(kind, MachineKinds.Address, path) { Attrs = attrs.With("path", path), Request = true, Deadline = deadline, NotBefore = notBefore };
        var sent = await seat.SendAsync(act, content).ConfigureAwait(false);
        if (sent.Verdict is Verdict.Denied or Verdict.NoAddress) return new Result(Fault.Refused, sent.Reason ?? "");
        var waiting = new TaskCompletionSource<Result>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (gate)
        {
            if (early.Remove(sent.Seq, out var answered)) return answered;
            calls[sent.Seq] = waiting;
        }
        return await waiting.Task.ConfigureAwait(false);
    }

    void Answer(long call, Result result)
    {
        lock (gate)
            if (calls.Remove(call, out var waiting)) waiting.SetResult(result);
            else early[call] = result;
    }

    /// <summary>Whether a notice is about a call: one that ends it completes it; a release only settles.</summary>
    bool Told(long call, string kind)
    {
        Fault? ends = kind switch
        {
            Kinds.Refused => Fault.Refused, Kinds.TimedOut => Fault.TimedOut, Kinds.Ended => Fault.Ended, Kinds.Interrupted => Fault.Interrupted,
            _ => null,
        };
        lock (gate)
        {
            if ((ends is null && kind != Kinds.Released) || !calls.TryGetValue(call, out var waiting)) return false;
            if (ends is { } fault && calls.Remove(call)) waiting.SetResult(new Result(fault, kind));
            return true;
        }
    }

    static Result Read(Message m) => m.Kind == MachineKinds.Fault
        ? new Result(Enum.GetValues<Fault>().FirstOrDefault(f => f <= Fault.Other && f.ToString() == (m.Attrs["fault"] as Value.Text)?.V, Fault.Other), m.Text ?? "")
        : new Result(null, Entry: m.Body.Length > 0 ? FileEntry.FromJson(m.Body) : null);
}
