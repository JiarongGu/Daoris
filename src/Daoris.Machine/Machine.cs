using Daoris.Kernel;

namespace Daoris.Machine;

/// <summary>A service's calls to the machine, sent from its own seat, each with its caller's deadline and, to send an act again after Busy, the time
/// it is sent no earlier than. A call returns the port's answer, or what the kernel said first. The service's loop hands every delivery to
/// <see cref="TakeAsync"/>, which takes the answers and notices about its calls and leaves the rest to the service.</summary>
public sealed class Machine(Seat seat)
{
    readonly Lock gate = new();
    readonly Dictionary<string, TaskCompletionSource<Result>> calls = new(StringComparer.Ordinal);
    readonly Dictionary<long, string> sent = [];

    public Task<Result> StatAsync(string path, DateTimeOffset deadline, DateTimeOffset? notBefore = null) =>
        Call(MachineKinds.Stat, path, Attrs.None, deadline, notBefore);

    /// <summary>The content travels beside the act, never in the record: from the send on it is the port's, or the kernel's to dispose.</summary>
    public Task<Result> WriteWholeAsync(string path, Stream content, DateTimeOffset deadline, DateTimeOffset? notBefore = null) =>
        Call(MachineKinds.Write, path, Attrs.None, deadline, notBefore, content);

    public Task<Result> CreateFolderAsync(string path, DateTimeOffset deadline, DateTimeOffset? notBefore = null) =>
        Call(MachineKinds.Folder, path, Attrs.None, deadline, notBefore);

    public Task<Result> MoveAsync(string path, string target, DateTimeOffset deadline, DateTimeOffset? notBefore = null) =>
        Call(MachineKinds.Move, path, Attrs.None.With(MachineKinds.Target, target), deadline, notBefore);

    public Task<Result> DeleteAsync(string path, DateTimeOffset deadline, DateTimeOffset? notBefore = null) =>
        Call(MachineKinds.Delete, path, Attrs.None, deadline, notBefore);

    /// <summary>Takes and settles an answer to one of its calls, or a notice of the kernel's about one; false for anything else.</summary>
    public async Task<bool> TakeAsync(Delivery d)
    {
        var m = d.Message.Message;
        var done = m.Kind is MachineKinds.Done or MachineKinds.Fault && m.Attrs[MachineKinds.Call] is Value.Text call ? End(call.V, Read(m))
            : m.Cause is { } cause && Told(cause, m.Kind);
        if (done) await seat.Done(d).ConfigureAwait(false);
        return done;
    }

    async Task<Result> Call(string kind, string path, Attrs attrs, DateTimeOffset deadline, DateTimeOffset? notBefore, IDisposable? content = null)
    {
        var call = Guid.NewGuid().ToString("N");
        var waiting = new TaskCompletionSource<Result>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (gate) calls[call] = waiting;
        var act = new Message(kind, MachineKinds.Address, path)
        {
            Attrs = attrs.With(MachineKinds.Path, path).With(MachineKinds.Call, call), Request = true, Deadline = deadline, NotBefore = notBefore,
        };
        var answer = await seat.SendAsync(act, content).ConfigureAwait(false);
        if (answer.Verdict is Verdict.Denied or Verdict.NoAddress) End(call, new Result(Fault.Refused, answer.Reason ?? ""));
        else lock (gate) if (calls.ContainsKey(call)) sent[answer.Seq] = call;
        return await waiting.Task.ConfigureAwait(false);
    }

    bool End(string call, Result result)
    {
        lock (gate)
        {
            if (!calls.Remove(call, out var waiting)) return false;
            foreach (var seq in sent.Where(p => p.Value == call).Select(p => p.Key).ToList()) sent.Remove(seq);
            waiting.SetResult(result);
            return true;
        }
    }

    /// <summary>Whether a notice is about a call: one that ends it completes it; a release only settles.</summary>
    bool Told(long seq, string kind)
    {
        Fault? ends = kind switch
        {
            Kinds.Refused => Fault.Refused, Kinds.TimedOut => Fault.TimedOut, Kinds.Ended => Fault.Ended, _ => null,
        };
        if (ends is null && kind != Kinds.Released) return false;
        string? call;
        lock (gate) if (!sent.TryGetValue(seq, out call)) return false;
        return ends is not { } fault || End(call, new Result(fault, kind));
    }

    static Result Read(Message m) => m.Kind == MachineKinds.Fault
        ? new Result(Enum.GetValues<Fault>().FirstOrDefault(f => f <= Fault.Other && f.ToString() == (m.Attrs["fault"] as Value.Text)?.V, Fault.Other), m.Text ?? "")
        : new Result(null, Entry: m.Body.Length > 0 ? FileEntry.FromJson(m.Body) : null);
}
