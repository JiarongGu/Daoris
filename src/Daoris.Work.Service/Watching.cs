using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Runtime;
using static Daoris.Runtime.Protocol.RuntimeProtocol;
using static Daoris.Work.Team;
using static Daoris.Work.WorkProtocol;

namespace Daoris.Work;

// Work that stands still while someone waits for it is told once to whoever can move it (note 77): its own writer, then its lead, then the person.
// Nothing here stops, restarts or replaces anyone (D45). Every step is on the record, so a restart neither repeats nor forgets one.
public sealed partial class WorkService
{
    // Where a session stands follows from these. Live text and readings of usage move nothing, and there can be very many.
    static readonly string[] Vital = [.. SessionFact.Watched.Except([Streamed, Trimmed, Malformed, Used, AccountUsed, Filled])];

    // Told a little after it was seen, so what stops together is told together.
    static readonly TimeSpan Soon = TimeSpan.FromMinutes(1);
    // How long a lead that was told has before the person is asked.
    static readonly TimeSpan LeadTime = TimeSpan.FromMinutes(10);

    readonly Dictionary<string, Session> live = [];
    readonly OpenCards cards = new();
    // Something may stand elsewhere than when the bell was last set.
    bool stirred = true;
    Task? bell;
    DateTimeOffset rings;

    Standing? At(string session) => Standing.Of(session, live.GetValueOrDefault, cards);

    /// <summary>A task as its readers get it, with where it and each unfinished part stand.</summary>
    BoardItem Shown(BoardItem task)
    {
        // Recovery can send an attempt before its old timer would have fired.
        var now = writes.Clock.GetUtcNow();
        DateTimeOffset? Scheduled(BoardItem item) => item.Failures.Find(f => f.Next > now && !InFlight(f.Attempt))?.Next;
        var parts = task.Children.Select(id => board[id]).Where(t => !t.Settled).ToDictionary(t => t.Id, t => board.StandingOf(t, At, Scheduled));
        return task with { Standing = board.StandingOf(task, At, Scheduled), Standings = parts.Count == 0 ? null : parts };
    }

    void Hear(Read read, SessionFact fact, bool replay)
    {
        var row = read.Message;
        // Its close ends a helper on the board.
        var root = board.RootOf(fact.Session);
        var step = team.Take(row, fact);
        lines.Hear(fact, row);
        // An act of an earlier writer can get its result while the next one is at work.
        if (!replay && Board.Doings.Contains(row.Message.Kind) && step.Task is { } done && team.Resulted(done).Length > 0) inbox.Enqueue((read, done.Id));
        if (fact is SessionFact.Requested { Parent: { } parent }) Follow(parent.Session);
        Follow(fact.Session);
        if (ReaderFact(fact, read.Pos)) return;
        var id = Observe(fact, root, read.Pos);
        if (replay) return;
        if (id is not null) inbox.Enqueue((read, id));
        // Whoever goes by what the person corrects is told, wherever it works.
        if (fact is SessionFact.Revised or SessionFact.Unsaid) foreach (var task in board.Touched) inbox.Enqueue((read, task.Id));
        foreach (var part in Waking(fact)) waking.Enqueue(part);

        void Follow(string id)
        {
            var was = live.GetValueOrDefault(id);
            if (was is null && fact is not SessionFact.Requested) return;
            var now = live[id] = Session.FoldStatus(was, fact, row.Seq, row.At);
            // Facts of one commit share its time, so compare where it stands and not only since when.
            stirred |= was is null || Standing.Of(was) != Standing.Of(now);
            if (fact is SessionFact.Became { State: SessionState.Done or SessionState.Failed }) live.Remove(id);
        }
    }

    // What someone has in hand while it cannot go on by itself, and when the next word about it is due.
    IEnumerable<(BoardItem Task, Standing Now, DateTimeOffset Due)> Still()
    {
        foreach (var task in board.All)
        {
            // Nobody waits for a root here, nor for a part its lead let go.
            if (task.Settled || task.Paused || task.Dropped || !task.Part) continue;
            if (board.StandingOf(task, At) is { With: not null, Since: { } since } now)
                yield return (task, now, Board.LastTold(task, now) is { } told ? told.At + LeadTime : since + Soon);
        }
    }

    // One timer for the earliest word due. An earlier one still running can ring for nothing.
    void Wake()
    {
        if (!stirred) return;
        stirred = false;
        if (Still().Select(s => (DateTimeOffset?)s.Due).Min() is not { } due) return;
        var now = writes.Clock.GetUtcNow();
        var at = due > now ? due : now + Soon;
        if (bell is not null && rings <= at) return;
        rings = at;
        pending.Add(bell = Task.Delay(at - now, writes.Clock, closing.Token));
    }

    async Task TellAsync()
    {
        bell = null;
        stirred = true;
        var now = writes.Clock.GetUtcNow();
        var still = Still().ToArray();
        try
        {
            foreach (var (task, stands, _) in still.Where(s => s.Due <= now && Board.LastTold(s.Task, s.Now) is not null))
                await RecordAsync(Tell(task, stands with { With = null }, "It still does not move. It is for the person now."));
            foreach (var told in still.Where(s => Board.LastTold(s.Task, s.Now) is null).GroupBy(s => (s.Now.With, Own: s.Now.With == $"session/{s.Task.Holder}")))
            {
                if (told.All(s => s.Due > now)) continue;
                var session = told.Key.With!["session/".Length..];
                if (told.Key.Own)
                    foreach (var (task, stands, _) in told.Where(s => s.Due <= now))
                        await CommitAsync([Tell(task, stands, "Its writer ended a turn with nothing handed back and was asked for it."),
                            Notify(task.Id, session, "Your last turn ended without hand_back, so nothing has been passed on and someone is waiting for it. "
                                + Owes(task) + " If something you cannot settle here is missing, hand back what you have and say what is missing.")]);
                else
                    // A conversation holds no task, so one of its parts carries the word to it.
                    await CommitAsync([.. told.Select(s => Tell(s.Task, s.Now, $"Its lead was told: {Words(s.Task, s.Now, now)}")),
                        Notify(board.Holding(session)?.Id ?? told.First().Task.Id, session, "Work you are waiting for does not move by itself. Nothing was stopped or restarted.\n"
                            + string.Concat(told.Select(s => $"\n- Task {s.Task.Id} ({s.Task.Title}): {Words(s.Task, s.Now, now)}{LastWords(s.Task)}"))
                            + "\n\nstatus with a task's id shows where it stands. What you may do about it is up to your tools: redirect answers or changes direction, "
                            + $"stop ends it, claim starts a ready one. The person is asked if it still stands like this in {LeadTime.TotalMinutes:0} minutes.")]);
            }
        }
        // A refused or expired word stays due and is tried again with the next bell.
        catch (Exception error) when (error is Refusal or RecordWrites.Expired) { }
    }

    static Message Tell(BoardItem task, Standing stands, string text) => Noting(task.Id, new(Author, text, Telling) { Standing = stands });

    static Message Notify(string task, string session, string text) => Offer(task, session, new([new(text)])) with { Attrs = Attrs.None.With(Notice, "true") };

    static string Words(BoardItem task, Standing now, DateTimeOffset at)
    {
        var minutes = (int)(at - now.Since!.Value).TotalMinutes;
        var time = minutes <= 1 ? "a minute" : $"{minutes} minutes";
        var programs = now.Busy switch { true => ", though its programs are at work", false => " and its programs are idle", _ => "" };
        return now switch
        {
            { Reason: "handBack" } => $"its writer {task.Holder} has ended its turn again with nothing handed back, {time} ago.",
            { Is: Stand.Lost, Reason: "failed" } => $"it lost its writer {time} ago and nobody has taken it up.",
            { Is: Stand.Lost } => $"its writer {task.Holder} has given no sign of life for {time} and none of its programs is left.",
            { Is: Stand.Unresponsive } => $"its writer {task.Holder} has given no sign of life for {time}{programs}.",
            { Reason: "stopped" } => $"it was stopped {time} ago and nobody has taken it up.",
            _ => $"it could start {time} ago and nobody has taken it up.",
        };
    }

    // What the writer said last, for a lead that can answer it.
    string LastWords(BoardItem task)
    {
        const int room = 800;
        if (task.Holder is not { } holder || live.GetValueOrDefault(holder)?.Entries.FindLast(e => e.Kind == Entry.Said)?.Text is not { Length: > 0 } said) return "";
        return "\n  It last said: " + (said.Length <= room ? said : said.Start(room) + Grounds.CutMark);
    }
}
