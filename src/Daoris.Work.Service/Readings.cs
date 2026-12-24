using System.Text.Json;
using Daoris.Copies;
using Daoris.Delivery;
using Daoris.Kernel;
using Daoris.Runtime;
using static Daoris.Runtime.Protocol.RuntimeProtocol;
using static Daoris.Work.Team;
using static Daoris.Work.WorkProtocol;

namespace Daoris.Work;

public sealed partial class WorkService
{
    readonly Dictionary<string, Reading> readings = [];
    readonly Dictionary<string, Reading> sessions = [];
    // Those a later reading of the same space took over from, until each has reported and given back its own room.
    readonly Dictionary<(string Space, long Claim), Reading> earlier = [];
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
        /// <summary>Where each part of the brief came from, the result it reads last.</summary>
        internal string? Sources { get; init; }
        /// <summary>The files the brief names, which the reader finds in its own folder.</summary>
        internal string? Files { get; init; }
        internal readonly CancellationTokenSource Stop = new();
        internal readonly CancellationTokenSource HandedBack = new();
        internal bool Returned => HandedBack.IsCancellationRequested;
        internal TaskCompletionSource<ReadReport> End { get; private set; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        // Starts keys each start attempt. Lost counts the readers a restart or a limit took, which alone earn another reader.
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
                        start.Place.Workspace != Task.Workspace || start.Place.Room != Task.Room || start.Brief != Brief ||
                        Session == Builder) failure = "Wrong reader or proof.";
                    break;
                case SessionFact.ActEnded { HandedBack: true }:
                    HandedBack.Cancel();
                    break;
                case SessionFact.Closed end:
                    End.TrySetResult(new(end.Session, end.Result, failure ?? end.Failed, end.Reader));
                    break;
                case SessionFact.Became { State: SessionState.Stopped } stop:
                    End.TrySetResult(new(fact.Session, null, stop.Why == AtLimit ? ReaderAtLimit : "The reader stopped."));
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
                var job = Job(task);
                var seat = readings[request.Copy.Id] = new(task, m.Re!.Value, job.Builder, request.Copy,
                    request.Check.Role!, request.Brief, request.Avoid, request.Deadline)
                    {
                        Lessons = board.Pinned(task, reader: true),
                        Sources = JsonSerializer.Serialize(JsonSerializer.Deserialize<Source[]>(request.Sources ?? "[]", Wire)!
                            .Append(new("result", SessionPrefix + job.Builder, request.Copy.Commit!)), Wire),
                        Files = Grounds.Request(task).Files,
                    };
                if (task.Status != "checking" || task.Stopping || task.Claim != seat.Claim || job.Copy is null || job.Copy.Id == seat.Id ||
                    task.Commit != request.Copy.Commit || request.Copy.Branch is not null ||
                    !task.Requirements.Any(r => r.Check == request.Check && r.State == "running") ||
                    replay && row.Seq <= Handle.AtOpen(new(Member.Name)).Through) seat.Stop.Cancel();
                if (!replay) pending.Add(ReadAsync(seat));
                return true;
            case DeliveryProtocol.ReadBack:
                if (Seated(m) is { } done)
                {
                    if (!earlier.Remove((m.Text!, done.Claim))) readings.Remove(m.Text!);
                    rooms.Remove(done.Room.Id);
                    if (done.Session is not null) sessions.Remove(done.Session);
                    done.Stop.Dispose();
                    done.HandedBack.Dispose();
                }
                return false;
            case ReadRoom:
                if (Seated(m) is { } roomed)
                    rooms[(roomed.Room = JsonSerializer.Deserialize<CopyLease>(m.Body, Wire)!).Id] = roomed;
                return true;
            case ReadRetry:
                if (replay && Seated(m) is { } retry)
                {
                    var replaces = Board.Replacing(m.Body) is not null;
                    if (m.Body == Start || replaces)
                    {
                        if (retry.Session is { } lost) sessions.Remove(lost);
                        retry.Restart();
                        if (replaces) retry.Lost++;
                    }
                    else retry.Stops++;
                }
                return false;
            case Start:
                if (replay && row.From == Handle.Consumer && m.Attrs["lease"] is Value.Text lease &&
                    (rooms.TryGetValue(lease.V, out var sent) || readings.TryGetValue(lease.V, out sent))) sent.Sent = true;
                return false;
            default: return false;
        }
    }

    // The reading a fact is of: the space's present one, or one it took over from.
    Reading? Seated(Message m) => readings.TryGetValue(m.Text!, out var now) && now.Claim == m.Re ? now : earlier.GetValueOrDefault((m.Text!, m.Re ?? 0));

    // True where the fact is a reader's own, which tells nothing about a writer.
    bool ReaderFact(SessionFact fact, long pos)
    {
        if (fact is SessionFact.Requested start)
        {
            if (start.Lease is null || !(rooms.TryGetValue(start.Lease, out var assigned) || readings.TryGetValue(start.Lease, out assigned)))
                return false;
            // The writer's own room names its reading too, until the reader has its own; only a read-only start is the reader.
            if (assigned.Task.Plain && (!start.ReadOnly || start.Lease != assigned.Room.Id)) return false;
            sessions[start.Session] = assigned;
        }
        else if (families.TryGetValue(fact.Session, out var family) && family.Root == fact.Session) family.Review?.Observe(fact, pos);
        if (!sessions.TryGetValue(fact.Session, out var reading)) return false;
        reading.Observe(fact);
        return true;
    }

    // Plain work's reader gets the request, the result and what others gave for it, never the writer's process, room or account of itself: it
    // reads in a room of its own, empty but for what it is given in the brief.
    void Seat(BoardItem task, bool replay)
    {
        var copy = Job(task).Copy!;
        var draft = task.Draft!;
        var writer = SessionPrefix + draft.Writer;
        // The request already carries direct replies. Follow their current sources once, without copying
        // the whole chain into every note or showing a colleague's working notes to the reader.
        var answers = board.Walk(task, part => part.Answered).Where(part => part.Parent is not null && part.Parent != task.Id)
            .Select(part => (Part: part, Reply: Grounds.Reply(part, board[part.Parent!]))).Select(back => Grounds.Under($"Answer to task {back.Part.Parent}", back.Reply.Text,
                new("answer", SessionPrefix + back.Part.LastSession, back.Part.Id), back.Reply.Files));
        // Confirm the writer's recorded actions in order, without introducing any of its private working notes.
        var notes = task.Notes.Reverse().Where(n => n.Author == writer && n.Action is null
            && (task.Brief.Contains(n.Text, StringComparison.Ordinal) || draft.Text.Contains(n.Text, StringComparison.Ordinal)))
            .Select(n => n.Text).ToArray();
        Statement[] confirmed = notes.Length == 0 ? [] : [new("\n\nThe task record confirms these note calls by this writer, quoted in the request or result."
            + "\n[Recorded notes in order]\n" + string.Join("\n", notes), new("confirmed", writer, task.Id))];
        // What others gave the writers, from the record itself. A writer's account of it, a hand-over included, is not evidence and stays with the writers.
        var evidence = Evidence.Account($"Evidence: what colleagues, helpers and tools gave while {writer} and those before it worked, as the record has it."
            + " It shows what each one said, not that it is right, and is no part of the request.",
            board.Walk(task, part => part.Answered).SelectMany(part => part.Evidence), task);
        var given = Grounds.Request(task).Then([.. answers, .. confirmed, .. evidence, new("\n\nResult:\n" + draft.Whole, new("result", writer, task.Id)) { Files = draft.Files ?? [] }]);
        var brief = "Read the result below against the request. " + DeliveryService.RequestOrder
            + " Judge whether it is what the request asked for: a result that only says what is missing, even what only the person can give,"
            + " is a fix unless the request asked for such an account."
            + "\nCall hand_back with result set to JSON text containing verdict (\"pass\" or \"fix\") and findings"
            + " (a string, required and nonblank for a fix). Do not change files and send nothing outside this folder."
            + "\n\nRequest:\n" + given.Text;
        // Read again with what the person added: whoever reads the same result by the request before lets go.
        if (readings.TryGetValue(copy.Id, out var before))
        {
            earlier[(copy.Id, before.Claim)] = before;
            before.Stop.Cancel();
        }
        // Everyone who wrote on it, whichever maker they were moved to, is no reader of it.
        var seat = readings[copy.Id] = new(task, task.Claim, draft.Writer, copy, ReaderRole, brief,
            [.. Job(task).Writers], writes.Clock.GetUtcNow() + ReaderTime) { Lessons = board.Pinned(task, reader: true), Sources = given.Sources, Files = given.Files };
        if (!replay) pending.Add(ReadAsync(seat));
    }

    static readonly TimeSpan ReaderTime = TimeSpan.FromHours(1);
    const int LostReaders = 2;
    const string ReaderAtLimit = "The reader's account reached its limit.";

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
                await Publish(DeliveryProtocol.ReadBack, JsonSerializer.Serialize(new ReadReport("", null, $"The reader had no room. {reason}"), Wire));
                return;
            }
        }
        var start = Attrs.None.With("role", seat.Role).With("folder", seat.Room.Path).With("lease", seat.Room.Id)
            .With("readOnly", "true").With("onLimit", Value.List(["stop"]))
            // The project's past work, where the reader's role is allowed it; a reader without it still reads. Of the work it checks, the
            // record shows it the request alone.
            .With("readerMay", Value.List([Records.RecordService.Name])).With("reads", board.Tree(task));
        if (!task.Plain) start = start.With("repository", task.Repository);
        if (task.Workspace is not null) start = start.With("workspace", task.Workspace);
        if (task.Room is not null) start = start.With("room", task.Room);
        if (seat.Avoid.Count > 0) start = start.With("avoid", Value.List(seat.Avoid));
        if (seat.Lessons is { } lessons) start = start.With("lessons", lessons);
        if (seat.Sources is { } sources) start = start.With("sources", sources);
        if (seat.Files is { } files) start = start.With(FilesAttr, files);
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
        // A failed reading already on record is still a failure. Only a reader that Runtime's restart or its account's limit took calls for a new one.
        var cause = report.Reason switch { LeaseEnded => Board.LostReader, ReaderAtLimit => Board.LimitedReader, _ => null };
        if (task.Plain && cause is not null &&
            !seat.Stop.IsCancellationRequested &&
            !closing.IsCancellationRequested && seat.Lost < LostReaders)
        {
            await Publish(ReadRetry, cause);
            seat.Restart();
            seat.Lost++;
            await ReadAsync(seat);
            return;
        }
        // The reader's room goes back before its verdict is folded, so a done task holds no room.
        if (seat.OwnRoom && !await RoomAsync(returning: true))
            report = report with { Reason = $"Could not confirm return of reader room {seat.Room.Id}. {report.Reason}".TrimEnd() };
        await Publish(DeliveryProtocol.ReadBack, JsonSerializer.Serialize(report, Wire));

        string Key(string operation, int attempt) => $"reading/{seat.Id}/{seat.Claim}/{operation}/{attempt}";

        // Taking ends at the reader's deadline or once Copies' refusals settle it. Even a stopped reader
        // owes its room back, with three chances to confirm the return before reporting failure.
        async Task<bool> RoomAsync(bool returning)
        {
            var copies = new CopyClient(Handle);
            var token = returning ? closing.Token : ct;
            const int returnAttempts = 3;
            var (alike, last) = (0, (string?)null);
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
                    var refused = e as CopyRefusedException;
                    (alike, last) = (refused?.Code is not { } code ? 0 : code == last ? alike + 1 : 1, refused?.Code);
                    // One that names no kind says nothing of passing.
                    if (!returning && refused is { Explicit: true } && (last is null || refused.Settles(alike))) return false;
                }
                if (returning && attempt + 1 == returnAttempts) return false;
                await Task.Delay(writes.Pause(alike), writes.Clock, token);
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
