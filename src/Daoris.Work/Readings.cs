using System.Text.Json;
using Daoris.Delivery;
using Daoris.Kernel;
using Daoris.Runtime;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Work;

public sealed partial class WorkService
{
    static readonly string[] ReaderFacts = [DeliveryService.Reading, DeliveryService.ReadBack, ReadRetry,
        Requested, Runtime.Protocol.RuntimeProtocol.Opened, RunOpened, TurnStarted, TurnRan, TurnEnded, RunClosed, Closed, Became, ActIntent, ActOutcome];

    readonly Dictionary<string, Reading> readings = [];
    readonly Dictionary<string, Reading> sessions = [];
    readonly CancellationTokenSource closing = new();

    // The watch owns the observation. A short session can finish before the
    // continuation of the start call even learns its id.
    sealed class Reading(BoardItem task, long claim, ReadingRequest request)
    {
        internal readonly BoardItem Task = task;
        internal readonly long Claim = claim;
        internal readonly ReadingRequest Request = request;
        internal readonly CancellationTokenSource Stop = new();
        internal readonly CancellationTokenSource HandedBack = new();
        internal bool Returned => HandedBack.IsCancellationRequested;
        internal readonly TaskCompletionSource<ReadReport> End = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal int Starts, Stops;
        internal bool Sent;
        internal string? Session;
        internal string Id => Request.Copy.Id;

        SessionFact.Opened? prepared;
        bool resident, observed, singleFamily;
        int run, turn;
        string? failure, result, revision;
        ActId? handBack;
        Report.Ran? tier;
        bool closed;

        internal void Observe(SessionFact fact)
        {
            switch (fact)
            {
                case SessionFact.Requested start:
                    Session = start.Session;
                    if (!start.ReadOnly || start.Parent is not null || start.Role != Request.Check.Role ||
                        start.AvoidFamily != Request.AvoidFamily ||
                        start.Folder != Request.Copy.Path || start.Place.Repository != Task.Repository ||
                        start.Place.Workspace != Task.Workspace || start.Brief != Request.Brief ||
                        Session == Task.Builder) failure = "Wrong reader or proof.";
                    break;
                case SessionFact.Opened attempt:
                    prepared = attempt;
                    break;
                case SessionFact.RunOpened opened:
                    resident = true;
                    run = opened.Run;
                    revision = prepared?.Hashes?.Revision;
                    singleFamily = prepared?.SingleFamily == true;
                    break;
                case SessionFact.TurnStarted started when started.Run == run && resident:
                    turn = started.Turn;
                    observed = false;
                    break;
                case SessionFact.TurnRan ran when (ran.Run, ran.Turn) == (run, turn):
                    observed = true;
                    break;
                case SessionFact.ActIntended { Door: HandBackDoor } act when (act.Act.Run, act.Act.Turn) == (run, turn):
                    handBack = act.Act;
                    break;
                case SessionFact.ActEnded { End: ActEnd.Done } act when act.Act == handBack:
                    HandedBack.Cancel();
                    break;
                case SessionFact.TurnEnded ended:
                    if (ended.InterruptedBy is not null || ended.Reason != "yielded" || !observed || (ended.Run, ended.Turn) != (run, turn))
                        failure = "The reading turn was interrupted.";
                    if (handBack?.Turn == ended.Turn && handBack.Run == ended.Run) tier = ended.Ran;
                    break;
                case SessionFact.RunClosed exit:
                    if (!resident || exit.Run != run || exit.Cause != RunCause.Runtime || exit.Exit is not 0)
                        failure = "The reader did not exit cleanly.";
                    resident = false;
                    break;
                case SessionFact.Closed end:
                    closed = true;
                    result = end.Result;
                    failure ??= end.Failed;
                    break;
                case SessionFact.Became { State: SessionState.Stopped }:
                    closed = true;
                    failure = "The reader stopped.";
                    break;
                case SessionFact.Became { State: SessionState.WaitingOnPerson } when !Returned:
                    Stop.Cancel();
                    break;
            }
            if (!closed || resident) return;
            if (revision is null || !Returned || tier is null) failure ??= "Incomplete reading.";
            End.TrySetResult(new(fact.Session, result, failure, tier?.Provider, tier?.Model, tier?.Effort,
                tier?.Family, singleFamily, Revision: revision));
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
                var seat = readings[request.Copy.Id] = new(task, m.Re!.Value, request);
                if (task.Status != "checking" || task.Stopping || task.Claim != seat.Claim || task.Copy is null || task.Copy.Id == seat.Id ||
                    task.Commit != request.Copy.Commit || request.Copy.Branch is not null ||
                    !task.Requirements.Any(r => r.Check == request.Check && r.State == "running") ||
                    replay && row.Seq <= Handle.AtOpen(new(Member.Name)).Through) seat.Stop.Cancel();
                if (!replay) pending.Add(ReadAsync(seat));
                return true;
            case DeliveryService.ReadBack:
                if (readings.Remove(m.Text!, out var done))
                {
                    if (done.Session is not null) sessions.Remove(done.Session);
                    done.Stop.Dispose();
                    done.HandedBack.Dispose();
                }
                return true;
            case ReadRetry:
                if (replay && readings.TryGetValue(m.Text!, out var retry))
                {
                    if (m.Body == Start) { retry.Starts++; retry.Sent = false; }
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

    async Task ReadAsync(Reading seat)
    {
        var request = seat.Request;
        var task = seat.Task;
        var left = request.Deadline - writes.Clock.GetUtcNow();
        using var expiry = new CancellationTokenSource(left > TimeSpan.Zero ? left : TimeSpan.Zero, writes.Clock);
        using var until = CancellationTokenSource.CreateLinkedTokenSource(seat.Stop.Token, expiry.Token, closing.Token);
        var ct = until.Token;
        var session = seat.Session;
        var reason = "The reader did not hand back a verdict.";
        var start = Attrs.None.With("role", request.Check.Role!).With("folder", request.Copy.Path).With("lease", seat.Id)
            .With("repository", task.Repository).With("readOnly", "true").With("onLimit", Value.List(["stop"]));
        if (task.Workspace is not null) start = start.With("workspace", task.Workspace);
        if (request.AvoidFamily is { } avoid) start = start.With("avoidFamily", avoid);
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
            if (session is not null && session != task.Builder && !seat.Returned)
            {
                using var owed = CancellationTokenSource.CreateLinkedTokenSource(seat.HandedBack.Token, closing.Token);
                try { await CallAsync(new(Stop, session), seat.Stops, owed.Token); }
                catch (OperationCanceledException) when (seat.Returned) { }
            }
            report = seat.Returned ? await seat.End.Task.WaitAsync(closing.Token)
                : new(session ?? "", null, expiry.IsCancellationRequested ? $"Reader deadline expired. {reason}" : reason,
                    Expired: expiry.IsCancellationRequested);
        }
        if (report.Session != (session ?? "") || session == task.Builder) report = new(session ?? "", null, "Wrong reader session.");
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
                        Request = true, Key = $"reading/{seat.Id}/{message.Kind}/{attempt}", Deadline = writes.Deadline,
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
