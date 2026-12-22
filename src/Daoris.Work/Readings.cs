using System.Text.Json;
using Daoris.Copies;
using Daoris.Delivery;
using Daoris.Kernel;
using Daoris.Runtime;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Work;

public sealed partial class WorkService
{
    static readonly string[] ReaderFacts = [DeliveryService.Reading, DeliveryService.ReadBack, ReadRetry, ReadRoom,
        Requested, Closed, Became, ActIntent, ActOutcome];

    readonly Dictionary<string, Reading> readings = [];
    readonly Dictionary<string, Reading> sessions = [];
    // A plain reader's own room, by its lease, so its start finds the reading it serves.
    readonly Dictionary<string, Reading> rooms = [];
    readonly CancellationTokenSource closing = new();

    // The watch can see the close before the start reply reaches the worker.
    sealed record Reading(BoardItem Task, long Claim, string? Builder, CopyLease Copy, string Role,
        string Brief, IReadOnlyList<string> Avoid, DateTimeOffset Deadline)
    {
        /// <summary>The project's guidance pinned when the reading was asked for, never a role's practice; its start, however
        /// late or often retried, hands this snapshot.</summary>
        internal string? Lessons { get; init; }
        internal readonly CancellationTokenSource Stop = new();
        internal readonly CancellationTokenSource HandedBack = new();
        internal bool Returned => HandedBack.IsCancellationRequested;
        internal TaskCompletionSource<ReadReport> End { get; private set; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        // Starts keys each start attempt; Lost counts only readers a restart took, which alone earn another reader.
        internal int Starts, Stops, Lost;
        internal bool Sent;
        internal string? Session;
        internal string Id => Copy.Id;
        /// <summary>Where the reader works: a project's proof copy, or plain work's room of the reader's own.</summary>
        internal CopyLease Room = Copy;
        internal bool OwnRoom => Room != Copy;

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
                    if (!start.ReadOnly || start.Parent is not null || start.Role != Role ||
                        !start.Avoid.SequenceEqual(Avoid) ||
                        start.Folder != Room.Path || (start.Place.Repository ?? "") != Task.Repository ||
                        start.Place.Workspace != Task.Workspace || start.Brief != Brief ||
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
                var seat = readings[request.Copy.Id] = new(task, m.Re!.Value, job.Builder, request.Copy,
                    request.Check.Role!, request.Brief, request.Avoid, request.Deadline) { Lessons = board.Pinned(task, reader: true) };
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
                    rooms.Remove(done.Room.Id);
                    if (done.Session is not null) sessions.Remove(done.Session);
                    done.Stop.Dispose();
                    done.HandedBack.Dispose();
                }
                // Plain work's verdict is a board fact; a project's is Delivery's.
                return !board[m.Subject].Plain;
            case ReadRoom:
                if (readings.TryGetValue(m.Text!, out var roomed) && roomed.Claim == m.Re)
                    rooms[(roomed.Room = JsonSerializer.Deserialize<CopyLease>(m.Body, Wire)!).Id] = roomed;
                return true;
            case ReadRetry:
                if (replay && readings.TryGetValue(m.Text!, out var retry) && retry.Claim == m.Re)
                {
                    if (m.Body is Start or LostReader)
                    {
                        if (retry.Session is { } lost) sessions.Remove(lost);
                        retry.Restart();
                        if (m.Body == LostReader) retry.Lost++;
                    }
                    else retry.Stops++;
                }
                return m.Body != LostReader;
            case Start:
                if (replay && row.From == Handle.Consumer && m.Attrs["lease"] is Value.Text lease &&
                    (rooms.TryGetValue(lease.V, out var sent) || readings.TryGetValue(lease.V, out sent))) sent.Sent = true;
                return false;
            case Requested:
                var start = (SessionFact.Requested)SessionFact.Read(m);
                if (start.Lease is null || !(rooms.TryGetValue(start.Lease, out var assigned) || readings.TryGetValue(start.Lease, out assigned)))
                    return false;
                // The writer's own room names its reading too, until the reader has its own; only a read-only start is the reader.
                if (assigned.Task.Plain && (!start.ReadOnly || start.Lease != assigned.Room.Id)) return false;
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

    // Plain work's reader gets the request and the result, never the writer's process, room or account of itself: it reads
    // in a room of its own, empty but for what it is given in the brief.
    void Seat(BoardItem task, bool replay)
    {
        var copy = dispatch[task.Id].Copy!;
        var draft = task.Draft!;
        // Confirm the writer's recorded actions in order, without introducing any of its private working notes.
        var notes = task.Notes.Reverse().Where(n => n.Author == SessionPrefix + draft.Writer && n.Action is null
            && (task.Brief.Contains(n.Text, StringComparison.Ordinal) || draft.Text.Contains(n.Text, StringComparison.Ordinal)))
            .Select(n => n.Text).ToArray();
        // StartBrief already carries direct replies. Follow their current sources once, without copying
        // the whole chain into every note or showing a colleague's working notes to the reader.
        var sources = board.Walk(task, (lead, part) => part.Answers(lead))
            .Where(part => part.Parent is not null && part.Parent != task.Id)
            .Select(part => $"\n\n[Answer to task {part.Parent}]\n" + Reply(part, board[part.Parent!]).Text);
        var brief = "Read the result below against the request and the changes the person made, oldest first; the last change wins."
            + " Judge whether it is what the request asked for: a result that only says what is missing, even what only the person can give,"
            + " is a fix unless the request asked for such an account."
            + "\nCall hand_back with result set to JSON text containing verdict (\"pass\" or \"fix\") and findings"
            + " (a string, required and nonblank for a fix). Do not change files and send nothing outside this room."
            + "\n\nRequest:\n" + StartBrief(task) + string.Concat(sources)
            + (notes.Length == 0 ? "" : "\n\nThe task record confirms these note calls by this writer, quoted in the request or result."
                + "\n[Recorded notes in order]\n" + string.Join("\n", notes))
            + "\n\nResult:\n" + draft.Text;
        var seat = readings[copy.Id] = new(task, task.Claim, draft.Writer, copy, ReaderRole, brief,
            [draft.Writer], writes.Clock.GetUtcNow() + ReaderTime) { Lessons = board.Pinned(task, reader: true) };
        if (!replay) pending.Add(ReadAsync(seat));
    }

    static readonly TimeSpan ReaderTime = TimeSpan.FromHours(1);
    const int LostReaders = 2;
    internal const string LostReader = "lost";

    async Task ReadAsync(Reading seat)
    {
        var task = seat.Task;
        var left = seat.Deadline - writes.Clock.GetUtcNow();
        using var expiry = new CancellationTokenSource(left > TimeSpan.Zero ? left : TimeSpan.Zero, writes.Clock);
        using var until = CancellationTokenSource.CreateLinkedTokenSource(seat.Stop.Token, expiry.Token, closing.Token);
        var ct = until.Token;
        var session = seat.Session;
        var reason = "The reader did not hand back a verdict.";
        ReadReport report;
        if (task.Plain && !seat.OwnRoom)
        {
            try { await RoomAsync(returning: false); }
            catch (OperationCanceledException) when (!closing.IsCancellationRequested) { }
            if (!seat.OwnRoom)
            {
                await Publish(DeliveryService.ReadBack, JsonSerializer.Serialize(new ReadReport("", null, $"The reader had no room. {reason}"), Wire));
                return;
            }
        }
        var start = Attrs.None.With("role", seat.Role).With("folder", seat.Room.Path).With("lease", seat.Room.Id)
            .With("readOnly", "true").With("onLimit", Value.List(["stop"]))
            // The project's past work, where the reader's role is allowed it; a reader without it still reads.
            .With("readerMay", Value.List([Records.RecordService.Name]));
        if (!task.Plain) start = start.With("repository", task.Repository);
        if (task.Workspace is not null) start = start.With("workspace", task.Workspace);
        if (seat.Avoid.Count > 0) start = start.With("avoid", Value.List(seat.Avoid));
        if (seat.Lessons is { } lessons) start = start.With("lessons", lessons);
        try
        {
            if (session is null)
            {
                var answer = await CallAsync(new(Start, task.Id) { Attrs = start, Re = seat.Claim, Body = seat.Brief },
                    seat.Starts, ct, seat.Sent);
                session = answer?.Subject;
            }
            ct.ThrowIfCancellationRequested();
            report = session is null ? new("", null, reason) : await seat.End.Task.WaitAsync(ct);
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
        // A failed reading already on record is still a failure. Only Runtime's lost lease calls for a new reader.
        if (task.Plain && report.Reason == LeaseEnded &&
            !seat.Stop.IsCancellationRequested &&
            !closing.IsCancellationRequested && seat.Lost < LostReaders)
        {
            await Publish(ReadRetry, LostReader);
            seat.Restart();
            seat.Lost++;
            await ReadAsync(seat);
            return;
        }
        // The reader's room goes back before its verdict is folded, so a done task holds no room.
        if (seat.OwnRoom && !await RoomAsync(returning: true))
            report = report with { Reason = $"Could not confirm return of reader room {seat.Room.Id}. {report.Reason}".TrimEnd() };
        await Publish(DeliveryService.ReadBack, JsonSerializer.Serialize(report, Wire));

        string Key(string operation, int attempt) => $"reading/{seat.Id}/{seat.Claim}/{operation}/{attempt}";

        // Taking ends at the reader's deadline or an explicit refusal. Even a stopped reader
        // owes its room back, with three chances to confirm the return before reporting failure.
        async Task<bool> RoomAsync(bool returning)
        {
            var copies = new CopyClient(Handle);
            var token = returning ? closing.Token : ct;
            const int returnAttempts = 3;
            for (var attempt = 0; ; attempt++)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    if (returning)
                    {
                        if (await copies.ReturnRoomAsync(seat.Room.Id, Key("return", attempt), writes.Deadline, token)) return true;
                    }
                    else if (await copies.TakeRoomAsync($"{Checkout(task)}-reader", Key("room", attempt), writes.Deadline, token)
                        is { Id.Length: > 0, Path.Length: > 0 } room)
                    {
                        // The ordered watch registers the room before it can see the session request.
                        await Publish(ReadRoom, JsonSerializer.Serialize(room, Wire));
                        seat.Room = room;
                        return true;
                    }
                    else reason = "No room.";
                }
                catch (Exception e) when (e is not (ObjectDisposedException or OperationCanceledException))
                {
                    reason = e.Message;
                    if (!returning && e is CopyRefusedException { Explicit: true }) return false;
                }
                if (returning && attempt + 1 == returnAttempts) return false;
                await Task.Delay(writes.Backoff, writes.Clock, token);
            }
        }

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
                        Request = true, Key = Key(message.Kind, attempt), Deadline = writes.Deadline,
                    }, cancel: token);
                    answer.Attachment?.Dispose();
                    if (answer.Reply?.Message is { } reply && (stopping
                        ? reply.Kind == CarriedOut && reply.Subject == message.Subject
                        : reply.Kind == Started && reply.Subject.Length > 0)) return reply;
                    reason = answer.Reply?.Message.Text ?? answer.Reason ?? answer.Word ?? "No reply.";
                    if (task.Plain && !stopping && answer.Reply?.Message.Kind == Refused) return null;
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
