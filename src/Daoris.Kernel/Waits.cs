using System.Collections.Frozen;

namespace Daoris.Kernel;

/// <summary>The kernel's waits, in memory only (note 36 says how they behave): the handles' calls, the readers' takes, and the rows about them the loop
/// settles itself. The loop steps through a batch with it, as with <see cref="Attachments"/>; the state is given at each call, since a batch not written
/// replaces it.</summary>
sealed class Waits
{
    static readonly FrozenSet<string> Notices = new[] { Kinds.Refused, Kinds.TimedOut, Kinds.Ended, Kinds.Released, Kinds.Interrupted }
        .ToFrozenSet(StringComparer.Ordinal);

    readonly HashSet<(string Reader, long Seq)> settling = [];
    readonly Dictionary<long, Caller> calls = [];
    readonly Dictionary<long, Taker> takes = [];

    /// <summary>The takes ended here, for the loop to interrupt in the next batch written (<see cref="Command.Interrupt"/>): an act whose handle detached may
    /// have started, so it is never handed to another. One its consumer's end or the kernel's open interrupted already is interrupted no further.</summary>
    public List<(string Reader, long Seq)> Cut { get; } = [];

    /// <summary>Whether a command, just before its step, is the loop's settling of a row about a call that ended first (its handle detached): it is not
    /// stepped, and the row stays owed, a plain message to the consumer's next handle. A take's notice is settled still: its token has fired.</summary>
    public bool Gone(Command command, Match? settles)
    {
        if (settles is not { Take: false } about || calls.ContainsKey(about.Wait) || command is not Command.Ack a) return false;
        settling.Remove((a.Reader, a.Seq));
        return true;
    }

    /// <summary>A call's send, right after its step: nothing yet where something about it is still to come (an open request, a held message, a request
    /// not yet due), else its answer at once: refused (denied, no address, or a resend of a key already used), or gone where it asks nothing.</summary>
    public static Answer? AtOnce(bool request, Sent sent, long last, State state) =>
        sent.Verdict is Verdict.Denied or Verdict.NoAddress ? new Answer(sent.Seq, null, Kinds.Refused, sent.Reason, null)
        : sent.Seq <= last ? new Answer(sent.Seq, null, Kinds.Refused, "a resend of a key already used is no call", null)
        : state.Requests.ContainsKey(sent.Seq) || state.Held.ContainsKey(sent.Seq) || request && state.Timers.ContainsKey(sent.Seq) ? null
        : new Answer(sent.Seq, null, null, null, null);

    /// <summary>A command of a batch not written: the loop's settling of a row, which is still owed, matched and settled again.</summary>
    public void Forget(Command command, Match? settles)
    {
        if (settles is not null && command is Command.Ack a) settling.Remove((a.Reader, a.Seq));
    }

    /// <summary>A command whose batch is in the record: the waits it makes or ends. Returns what its sender is given: what an accepted take or settling made
    /// the reader's, none where the loop settled a row about a wait (a reply's attachment is its caller's then).</summary>
    public IDisposable? Committed(Command command, Outcome outcome, Dictionary<(string Reader, long Seq), IDisposable> theirs, IReadOnlyList<Handle> handles,
        Caller? caller, Answer? atOnce, Taker? taker, Match? settles)
    {
        IDisposable? given = null;
        switch (command)
        {
            case Command.Send { Message.ReplyTo: { } to } send when outcome.Changes.Closed.Contains(to) && takes.Remove(to, out var answered):
                if (answered.Handle.Consumer != send.From) answered.Fire();   // only its reader's own answer ends a take without firing it
                break;
            case Command.Take t when outcome.Sent?.Verdict == Verdict.Delivered && taker is { } take:
                theirs.Remove((t.Reader, t.Seq), out given);
                takes[t.Seq] = take;
                if (!handles.Contains(take.Handle)) Interrupt(h => h == take.Handle, "its handle detached");
                break;
            case Command.Nack n when outcome.Changes.Opened.Exists(r => r.Seq == n.Seq && !r.Taken):
                takes.Remove(n.Seq);   // given back: no longer this reader's take, and nothing of it fires
                break;
            case Command.Ack a:
                var done = outcome.Changes.Done.Contains((a.Reader, a.Seq));
                if (done) theirs.Remove((a.Reader, a.Seq), out given);
                if (settles is not { } about) break;
                settling.Remove((a.Reader, a.Seq));
                if (done) Settled(about, given);
                given = null;
                break;
        }
        if (caller is { } call)
            if (atOnce is not null) call.Done.TrySetResult(atOnce);
            else
            {
                calls[outcome.Sent!.Seq] = call;
                if (!handles.Contains(call.Handle)) Interrupt(h => h == call.Handle, "its handle detached");
            }
        return given;
    }

    /// <summary>The consumers a batch in the record ended, their helpers among them: the waits of their handles end.</summary>
    public void Ended(Changes changes)
    {
        var ended = changes.Consumers.Where(p => p.Ended is not null).Select(p => p.Id).ToHashSet();
        if (ended.Count > 0) Interrupt(h => ended.Contains(h.Consumer), "its consumer ended");
    }

    /// <summary>Whether the loop is settling a row itself.</summary>
    public bool Settling(string reader, long seq) => settling.Contains((reader, seq));

    /// <summary>What wait a row is about, if any: the loop settles such a row itself from now on.</summary>
    public Match? About(string reader, Stored st, State state)
    {
        if (Find(reader, st, state) is not { } about) return null;
        settling.Add((reader, st.Seq));
        return about;
    }

    /// <summary>What wait a row is about, in the box it was sent to: the end of a take, in the box that took it and not told yet (a take is served
    /// before a call waiting in the same box), whose token fires now; else a reply to a call or a notice of the kernel's naming it, in a box its caller
    /// reads. A request's release is progress: it ends no call.</summary>
    Match? Find(string reader, Stored st, State state)
    {
        var m = st.Message;
        if (reader != m.To) return null;
        if (st.From is null && m.Cause is { } cause && Notices.Contains(m.Kind))
        {
            if (m.Kind == Kinds.Ended && takes.TryGetValue(cause, out var take) && take.Reader == reader && (take.Told ?? st.Seq) == st.Seq)
            {
                take.Told = st.Seq;
                take.Fire();
                return new Match(cause, st, Take: true, Ends: true);
            }
            return calls.TryGetValue(cause, out var call) && state.Reads(call.Handle.Consumer, reader) ? new Match(cause, st, false, m.Kind != Kinds.Released || !call.Request) : null;
        }
        return st.From is not null && m.ReplyTo is { } to && calls.TryGetValue(to, out var asked) && state.Reads(asked.Handle.Consumer, reader) ? new Match(to, st, false, true) : null;
    }

    /// <summary>A row about a wait, settled by the loop and that in the record: a take's notice ends the take; a reply, or a notice that ends a call,
    /// completes it, the reply's attachment its caller's (disposed where the call is gone).</summary>
    void Settled(Match about, IDisposable? given)
    {
        if (about.Take && takes.TryGetValue(about.Wait, out var take) && take.Told == about.Row.Seq) takes.Remove(about.Wait);
        if (!about.Take && about.Ends && calls.Remove(about.Wait, out var call))
            call.Done.TrySetResult(about.Row.From is null ? new Answer(about.Wait, null, about.Row.Message.Kind, null, null)
                : new Answer(about.Wait, about.Row, null, null, given));
        else Attachments.Drop(given);
    }

    /// <summary>The waits of the handles a predicate picks (one detached, those of a consumer ended, every one where the kernel stopped): a call ends
    /// interrupted, a take's token fires and the take is cut.</summary>
    public void Interrupt(Func<Handle, bool> whose, string reason)
    {
        foreach (var (seq, call) in calls.Where(p => whose(p.Value.Handle)).ToList())
        {
            calls.Remove(seq);
            call.Done.TrySetResult(new Answer(seq, null, Kinds.Interrupted, reason, null));
        }
        foreach (var (seq, take) in takes.Where(p => whose(p.Value.Handle)).ToList())
        {
            takes.Remove(seq);
            take.Fire();
            Cut.Add((take.Reader, seq));
        }
    }

    /// <summary>A handle awaiting a send's answer.</summary>
    public sealed record Caller(Handle Handle, bool Request)
    {
        public TaskCompletionSource<Answer> Done { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    /// <summary>A request a handle's reader took, its token, and the notice that told it ended.</summary>
    public sealed class Taker(Handle handle, string reader)
    {
        readonly CancellationTokenSource ended = new();
        public Handle Handle => handle;
        public string Reader => reader;
        public long? Told { get; set; }
        public CancellationToken Ended => ended.Token;
        public void Fire() => _ = ended.CancelAsync();   // the token's callbacks are the reader's, never run on the loop
    }

    /// <summary>A row lent to the loop: the wait it is about (a take's, or a call's, and whether it ends the call).</summary>
    public sealed record Match(long Wait, Stored Row, bool Take, bool Ends);
}
