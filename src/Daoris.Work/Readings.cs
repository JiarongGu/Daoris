using System.Text.Json;
using Daoris.Delivery;
using Daoris.Kernel;
using Daoris.Runtime;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Work;

public sealed partial class WorkService
{
    static readonly string[] ReaderFacts = [DeliveryService.Reading, DeliveryService.ReadBack, ReadRetry,
        Requested, Closed, Became, ActIntent, ActOutcome];

    readonly Dictionary<string, Reading> readings = [];
    readonly Dictionary<string, Reading> sessions = [];
    readonly CancellationTokenSource closing = new();

    // The watch can see the close before the start reply reaches the worker.
    sealed class Reading(BoardItem task, long claim, ReadingRequest request, string? builder)
    {
        internal readonly BoardItem Task = task;
        internal readonly string? Builder = builder;
        internal readonly long Claim = claim;
        internal readonly ReadingRequest Request = request;
        internal readonly CancellationTokenSource Stop = new();
        internal readonly CancellationTokenSource HandedBack = new();
        internal bool Returned => HandedBack.IsCancellationRequested;
        internal TaskCompletionSource<ReadReport> End { get; private set; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal int Starts, Stops;
        internal bool Sent;
        internal string? Session;
        internal string Id => Request.Copy.Id;

        string? failure;

        // A start retried after its reader was lost waits for a new session and its own end.
        internal void Restart()
        {
            Starts++;
            Sent = false;
            Session = null;
            failure = null;
            if (End.Task.IsCompleted) End = new(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        internal void Observe(SessionFact fact)
        {
            // A reader lost to a restart can still report; only the current reader's facts end this reading.
            if (fact is not SessionFact.Requested && fact.Session != Session) return;
            switch (fact)
            {
                case SessionFact.Requested start:
                    Session = start.Session;
                    if (!start.ReadOnly || start.Parent is not null || start.Role != Request.Check.Role ||
                        !start.Avoid.SequenceEqual(Request.Avoid) ||
                        start.Folder != Request.Copy.Path || (start.Place.Repository ?? "") != Task.Repository ||
                        start.Place.Workspace != Task.Workspace || start.Brief != Request.Brief ||
                        Session == Builder) failure = "Wrong reader or proof.";
                    break;
                case SessionFact.ActEnded { HandedBack: true }:
                    HandedBack.Cancel();
                    break;
                case SessionFact.Closed end:
                    End.TrySetResult(new(end.Session, end.Result, failure ?? end.Failed, end.Reader));
                    break;
                case SessionFact.Became { State: SessionState.Stopped }:
                    End.TrySetResult(new(fact.Session, null, "The reader stopped."));
                    break;
                case SessionFact.Became { State: SessionState.WaitingOnPerson } when !Returned:
                    Stop.Cancel();
                    break;
            }
        }
    }

    bool ReadingFact(Read read, bool replay)
    {
        var row = read.Message;
        var m = row.Message;
        switch (m.Kind)
        {
            case DeliveryService.Reading:
                var request = JsonSerializer.Deserialize<ReadingRequest>(m.Body, Wire)!;
                var task = board[m.Subject];
                var job = dispatch[task.Id];
                var seat = readings[request.Copy.Id] = new(task, m.Re!.Value, request, job.Builder);
                if (task.Status != "checking" || task.Stopping || task.Claim != seat.Claim || job.Copy is null || job.Copy.Id == seat.Id ||
                    task.Commit != request.Copy.Commit || request.Copy.Branch is not null ||
                    !task.Requirements.Any(r => r.Check == request.Check && r.State == "running") ||
                    replay && row.Seq <= Handle.AtOpen(new(Member.Name)).Through) seat.Stop.Cancel();
                if (!replay) pending.Add(ReadAsync(seat));
                return true;
            case DeliveryService.ReadBack:
                if (readings.TryGetValue(m.Text!, out var done) && done.Claim == m.Re)
                {
                    readings.Remove(m.Text!);
                    if (done.Session is not null) sessions.Remove(done.Session);
                    done.Stop.Dispose();
                    done.HandedBack.Dispose();
                }
                // Plain work's verdict is a board fact; a project's is Delivery's.
                return !board[m.Subject].Plain;
            case ReadRetry:
                if (replay && readings.TryGetValue(m.Text!, out var retry))
                {
                    if (m.Body == Start)
                    {
                        if (retry.Session is { } lost) sessions.Remove(lost);
                        retry.Restart();
                    }
                    else retry.Stops++;
                }
                return true;
            case Start:
                if (replay && row.From == Handle.Consumer && m.Attrs["lease"] is Value.Text lease &&
                    readings.TryGetValue(lease.V, out var sent)) sent.Sent = true;
                return false;
            case Requested:
                var start = (SessionFact.Requested)SessionFact.Read(m);
                if (start.Lease is null || !readings.TryGetValue(start.Lease, out var assigned)) return false;
                // Plain work's writer and reader share its room; only a read-only start is the reader.
                if (assigned.Task.Plain && !start.ReadOnly) return false;
                sessions[start.Session] = assigned;
                assigned.Observe(start);
                return true;
            default:
                if (!ReaderFacts.Contains(m.Kind)) return false;
                if (m.Kind is ActIntent or ActOutcome && families.TryGetValue(m.Subject, out var family) && family.Root == m.Subject)
                    family.Review?.Observe(m, read.Pos);
                if (!sessions.TryGetValue(m.Subject, out var reading)) return m.Kind is not (Closed or Became);
                reading.Observe(SessionFact.Read(m));
                return true;
        }
    }

    // Plain work's reader gets the request and the result, never the writer's process or its account of itself.
    void Seat(BoardItem task, bool replay)
    {
        var copy = dispatch[task.Id].Copy!;
        var brief = "Read the result below against the request and the changes the person made, oldest first; the last change wins."
            + "\nCall hand_back with result set to JSON text containing verdict (\"pass\" or \"fix\") and findings"
            + " (a string, required and nonblank for a fix). Do not change files and send nothing outside this room."
            + "\n\nRequest:\n" + StartBrief(task) + "\n\nResult:\n" + task.Draft!.Text;
        var seat = readings[copy.Id] = new(task, task.Claim, new(new("plain", null, 0, ReaderRole), copy, brief,
            [task.Draft.Writer], writes.Clock.GetUtcNow() + ReaderTime), task.Draft.Writer);
        if (!replay) pending.Add(ReadAsync(seat));
    }

    static readonly TimeSpan ReaderTime = TimeSpan.FromHours(1);
    const int LostReaders = 2;

    async Task ReadAsync(Reading seat)
    {
        var request = seat.Request;
        var task = seat.Task;
        var left = request.Deadline - writes.Clock.GetUtcNow();
        using var expiry = new CancellationTokenSource(left > TimeSpan.Zero ? left : TimeSpan.Zero, writes.Clock);
        using var until = CancellationTokenSource.CreateLinkedTokenSource(seat.Stop.Token, expiry.Token, closing.Token);
        var ct = until.Token;
        var session = seat.Session;
        // A reader requested before this start of Work did not survive the restart with its folder lease.
        var inherited = session is not null;
        var reason = "The reader did not hand back a verdict.";
        var start = Attrs.None.With("role", request.Check.Role!).With("folder", request.Copy.Path).With("lease", seat.Id)
            .With("readOnly", "true").With("onLimit", Value.List(["stop"]));
        if (!task.Plain) start = start.With("repository", task.Repository);
        if (task.Workspace is not null) start = start.With("workspace", task.Workspace);
        if (request.Avoid.Count > 0) start = start.With("avoid", Value.List(request.Avoid));
        ReadReport report;
        try
        {
            if (session is null)
            {
                var answer = await CallAsync(new(Start, task.Id) { Attrs = start, Re = seat.Claim, Body = request.Brief },
                    seat.Starts, ct, seat.Sent);
                session = answer?.Subject;
            }
            ct.ThrowIfCancellationRequested();
            report = await seat.End.Task.WaitAsync(ct);
        }
        catch (OperationCanceledException) when (!closing.IsCancellationRequested)
        {
            // Hand-back transfers cleanup to Runtime. It can win while Stop is
            // in flight or backing off, and its exit still decides the proof.
            if (session is not null && session != seat.Builder && !seat.Returned)
            {
                using var owed = CancellationTokenSource.CreateLinkedTokenSource(seat.HandedBack.Token, closing.Token);
                try { await CallAsync(new(Stop, session), seat.Stops, owed.Token); }
                catch (OperationCanceledException) when (seat.Returned) { }
            }
            report = seat.Returned ? await seat.End.Task.WaitAsync(closing.Token)
                : new(session ?? "", null, expiry.IsCancellationRequested ? $"Reader deadline expired. {reason}" : reason,
                    Expired: expiry.IsCancellationRequested);
        }
        if (report.Session != (session ?? "") || session == seat.Builder) report = new(session ?? "", null, "Wrong reader session.");
        // Plain work seats one new reader for a reader lost to a restart; a second loss goes to the person with its reason.
        if (task.Plain && inherited && DeliveryService.Judge(report, s => s != seat.Builder, null).Miss is not null &&
            !seat.Stop.IsCancellationRequested &&
            !closing.IsCancellationRequested && seat.Starts < LostReaders)
        {
            await Publish(ReadRetry, Start);
            seat.Restart();
            await ReadAsync(seat);
            return;
        }
        await Publish(DeliveryService.ReadBack, JsonSerializer.Serialize(report, Wire));

        Task Publish(string kind, string body) => writes.RetryAsync(() => Handle.SendAdmittedAsync(
            new(kind, task.Id) { Re = seat.Claim, Text = seat.Id, Body = body }), closing.Token);

        // Only the watch's recorded retry advances the key after a replacement.
        async Task<Message?> CallAsync(Message message, int attempt, CancellationToken token, bool rejoin = false)
        {
            var stopping = message.Kind == Stop;
            for (; ; attempt++)
            {
                if (stopping && seat.End.Task.IsCompleted) return null;
                if (!rejoin) token.ThrowIfCancellationRequested();
                rejoin = false;
                try
                {
                    var answer = await Handle.CallAsync(message with
                    {
                        Request = true, Key = $"reading/{seat.Id}/{seat.Claim}/{message.Kind}/{attempt}", Deadline = writes.Deadline,
                    }, cancel: token);
                    answer.Attachment?.Dispose();
                    if (answer.Reply?.Message is { } reply && (stopping
                        ? reply.Kind == CarriedOut && reply.Subject == message.Subject
                        : reply.Kind == Started && reply.Subject.Length > 0)) return reply;
                    reason = answer.Reply?.Message.Text ?? answer.Reason ?? answer.Word ?? "No reply.";
                }
                catch (Exception e) when (e is not ObjectDisposedException) { reason = e.Message; }
                token.ThrowIfCancellationRequested();
                if (stopping && seat.End.Task.IsCompleted) return null;
                await Publish(ReadRetry, message.Kind);
                await Task.Delay(writes.Backoff, writes.Clock, token);
            }
        }
    }
}
