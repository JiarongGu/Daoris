using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using F = Daoris.Runtime.SessionFact;

namespace Daoris.Views;

/// <summary>One transcript as a person reads it. What was said is its spine. Each stretch of work between two passages is one line over its
/// acts, and one line closes each turn over what launched, instructed and measured it. The runtime owns current state. These rows keep what
/// the person can inspect later, including evidence that drops out of the model window.</summary>
sealed class SessionRows(string role, WorkMessages messages)
{
    // The spine, oldest first. The live turn and the messages no turn has taken stand below it until they settle into it.
    readonly List<string> order = [];
    readonly List<string> queued = [];
    readonly Dictionary<string, Row> rows = [];
    readonly Dictionary<string, string> under = [];
    readonly Dictionary<string, Act> acts = [];
    readonly Dictionary<long, string> questions = [];
    // The draft being written, the turn that has not ended, the one before it, and the stretch still growing.
    string? stream, live, last, growing;
    Session? current;
    bool person;
    readonly Voices voices = new(role);
    // Who said or did a line. It keeps the voice it was told with, which its first report can still name.
    readonly Dictionary<string, ModelVoice> spoken = [];
    BranchPoint? origin;
    // The line of the room the person asked for, until the agent's next turn begins. What the runtime opens and runs for it belongs under it.
    string? room;
    // The person's words the turn at work answers, and which of its lines do.
    string? input;
    readonly Dictionary<string, string> answering = [];
    // The hand-over still waiting to learn what runs after it.
    (string Id, Handover Move)? moving;
    readonly List<string> relayed = [];
    public SessionOutputs Outputs { get; } = new();

    // A running turn stands above what it has not taken. Until it starts, its line waits below the message that asked for it.
    internal List<string> Lines()
    {
        var turning = current is { Turning: true };
        List<string> lines = [.. order];
        if (live is not null && turning) lines.Add(live);
        lines.AddRange(queued);
        if (live is not null && !turning) lines.Add(live);
        return lines;
    }

    /// <summary>Every move from one model to the next, oldest first, however far back its line is.</summary>
    internal IEnumerable<Relayed> Relays => relayed.Select(id => rows[id]).Select(row => new Relayed(row.Id, row.Since, row.Words, row.Detail!) { Failed = row.Evidence.Move?.Failed });

    internal Row this[string id] => rows[id];
    internal Row? Find(string id) => rows.GetValueOrDefault(id);
    /// <summary>The line a row opens under, or the row itself where it is one.</summary>
    internal string? Holder(string row) => under.GetValueOrDefault(row) ?? (rows.ContainsKey(row) ? row : null);
    /// <summary>The person's words a line of the agent's answers.</summary>
    internal string? Asked(string line) => answering.GetValueOrDefault(line);
    internal Act? ActOn(string row) => acts.GetValueOrDefault(row);

    Row Told(string id)
    {
        var row = rows[id];
        return spoken.GetValueOrDefault(id) is { } voice ? row with { Who = voice.Name, Version = Math.Max(row.Version, voice.Version) } : row;
    }

    /// <summary>These lines, each followed by what it holds.</summary>
    internal IEnumerable<(Row Row, bool Line)> All(IEnumerable<string> lines)
    {
        foreach (var id in lines)
        {
            var row = Told(id);
            yield return (id == stream ? row with { Text = string.Concat(current!.Fragments) } : row, true);
            foreach (var child in row.Children) yield return (rows[child], false);
        }
    }

    /// <summary>The files handed over with what was said to the agent, oldest first. The same one again under its name is no new version, and one taken back
    /// with its words was never handed over.</summary>
    public IReadOnlyList<PaneMaterial> Materials()
    {
        List<PaneMaterial> found = [];
        FileRevisions revisions = new();
        var batches = rows.Values.Where(r => r.Evidence.Entry?.Kind is Entry.Brief or Entry.Message or Entry.Question
            && r.State?.Key != "status.unsaid").OrderBy(r => r.First).Select(row =>
        {
            var (_, files) = NamedFile.Read(row.Text ?? "", row.Evidence.Entry!.Files, out var messageEnd);
            revisions.Reserve(row.Text ?? "", files);
            return (row, files, messageEnd);
        }).ToArray();
        HashSet<(string, int)> seen = [];
        foreach (var (row, files, messageEnd) in batches)
        {
            var first = found.Count;
            foreach (var file in files)
            {
                var version = revisions.Number(file);
                if (seen.Add((file.Name, version))) found.Add(new(file.Name, version, row.Since, row.Id, file.Text, file.File));
            }
            // A repeated version has no new card here. Keep the source intact unless this line can show the entire batch.
            if (messageEnd is not null && files.Count > 0 && found.Count - first == files.Count)
                found[first] = found[first] with { MessageEnd = messageEnd };
        }
        return found;
    }

    public ActDetail? Detail(string row) => acts.GetValueOrDefault(row)?.Detail();

    // An entry keeps the class its act was judged by, not the words its driver had for it.
    static Deed Does(ActClass of) => of switch
    {
        ActClass.Read => Deed.Read, ActClass.Write => Deed.Edit, ActClass.Run => Deed.Run, ActClass.Fetch => Deed.Fetch,
        ActClass.Helper => Deed.Delegate, _ => Deed.Other,
    };

    static bool Active(Session s) =>
        s.State is SessionState.Queued or SessionState.Starting or SessionState.Working or SessionState.Acting or SessionState.Stopping;

    /// <summary>The person began it in their own words. A task's brief is composed for its writer, with how to hand back.</summary>
    internal static bool Talks(F.Requested start) => start is { Parent: null, Task: null };

    Voice Speaks(Entry entry) => entry.Kind switch
    {
        Entry.Said or Entry.Partial or Entry.Thought or Entry.Summary => Voice.Agent,
        Entry.Message when entry.From == RuntimeProtocol.Person => Voice.Person,
        Entry.Brief when person => Voice.Person,
        _ => Voice.Other,
    };

    // The line carries the words. Its evidence says where they came from, so they travel once.
    static Entry Bare(Entry entry) => entry with { Text = "" };

    public void Apply(Observation read)
    {
        var (fact, pos, seq, re, at) = read;
        var before = current;
        var session = current = Session.Fold(before, fact, seq);
        Outputs.Observe(fact, before, session, seq, at);
        var handover = voices.Observe(fact, session, read.Pos);
        var evidence = new Evidence(seq, re);
        var id = $"session/{session.Id}";
        var worked = new HashSet<string>();
        if (fact is F.TurnStarted && !session.Shortening && !session.AwaitsRoom) room = null;
        var tidying = session.Shortening || !session.Turning && !session.HasNext ? room : null;
        Row New(string key, string kind, Words? words = null) =>
            new(key, kind, pos, words ?? new($"views.{kind}"), at, at, evidence) { First = pos };
        Row Touch(Row row) => row with
        {
            Version = pos, At = at, Evidence = row.Evidence with { Seq = seq, Re = re },
        };
        Row Item(string kind, string key, Words? words = null)
        {
            var name = $"{id}/{kind}/{key}";
            return rows.TryGetValue(name, out var row) ? Touch(row) : New(name, kind, words);
        }

        // A line of its own, in the place it first took.
        void Line(Row row)
        {
            if (!rows.ContainsKey(row.Id)) order.Add(row.Id);
            rows[row.Id] = row;
        }
        void Under(string holder, Row row)
        {
            if (under.TryAdd(row.Id, holder)) rows[holder] = rows[holder] with { Version = pos, Children = [.. rows[holder].Children, row.Id] };
            rows[row.Id] = row;
        }
        void Work(Row row)
        {
            if (!under.TryGetValue(row.Id, out var holder))
            {
                // It is called by the line it begins with, since the lines a conversation took along can bring several at once.
                if (order.Count == 0 || rows[order[^1]] is not { Kind: "work", Children.Count: < Stretch.Most }) Line(New($"{id}/work/{row.Id[(id.Length + 1)..]}", "work"));
                holder = order[^1];
                spoken.TryAdd(holder, voices.Now);
            }
            Under(holder, row);
            worked.Add(holder);
        }

        // The line of the turn that runs, or of the next one from the moment something asks for it.
        Row Live()
        {
            var turn = Turn(session.Turning ? session.Turn : session.Turn + 1);
            if (live is not null) return turn;
            rows[live = turn.Id] = turn = turn with { State = new("status.opening") };
            return turn;
        }
        void Begin()
        {
            if (tidying is null) Live();
        }
        Row Turn(int n) => Item("turn", $"{n}", Words.Number("views.turn", n));
        // What launched, instructed or measured a turn opens under its line.
        void Aside(Row row) => Under(under.GetValueOrDefault(row.Id) ?? tidying ?? live ?? last ?? Live().Id, row);
        Row Run(int n)
        {
            var row = Item("run", $"{n}", Words.Number("views.run", n));
            return row with { Evidence = row.Evidence with { Run = n } };
        }
        void PutRun(Row run)
        {
            if (order.Contains(run.Id)) rows[run.Id] = run;
            else Aside(run);
        }
        Row Limit(string key) => Item("limit", $"{seq}", new($"views.limit.{key}"));

        if (before?.ExitWaitRun is { } prior && prior != session.ExitWaitRun) PutRun(Run(prior) with { Wait = null });
        if (before?.Run == session.Run && before.Measurement != session.Measurement)
        {
            var measured = Run(session.Run);
            PutRun(measured with { Evidence = measured.Evidence with { Fill = session.Measurement } });
        }

        void Enter(Entry entry, Evidence? source = null)
        {
            var reply = messages.Return(entry);
            var row = Item("entry", $"{entry.N}", reply?.Change ?? Words.Author(entry.Kind, entry.From, entry.Seat)) with
            {
                Text = reply?.Text ?? entry.Text, Groups = reply?.Place, Returned = reply?.Result, Voice = Speaks(entry), Evidence = (source ?? evidence) with { Entry = Bare(entry) },
            };
            if (row.Voice == Voice.Agent) spoken.TryAdd(row.Id, voices.Now);
            if (entry.Kind is Entry.Said or Entry.Partial && input is not null) answering[row.Id] = input;
            if (entry.Kind == Entry.Thought) Work(row);
            // The runtime's own requests to the model, and what it made of a full window, explain a turn. No one said them.
            else if (entry.Kind is Entry.Instructions or Entry.Summarise or Entry.Summary) Aside(row);
            else if (session.Waiting.Contains(entry.N) || session.OpenOffers.Contains(entry.N))
            {
                queued.Add(row.Id);
                rows[row.Id] = row;
            }
            else if (stream is not null && session.Fragments.IsEmpty)
            {
                var draft = rows[stream];
                order[order.LastIndexOf(stream)] = row.Id;
                rows[row.Id] = row with { Since = draft.Since, First = draft.First, Was = stream };
                rows.Remove(stream);
                spoken.Remove(stream);
                stream = null;
            }
            else if (entry.Kind == Entry.Said && Outputs.Result(seq)?.Kind == "handBack" && last is not null && order.LastOrDefault() == last)
            {
                order.Insert(order.Count - 1, row.Id);
                rows[row.Id] = row;
            }
            else Line(row);
        }

        // A line it took along reads as it did there. Its act has only what the entry kept of it, and no time of its own.
        void Take(Entry entry, string source)
        {
            if (entry is not { Act: { } name, Call: { } call })
            {
                Enter(entry);
                var key = $"{id}/entry/{entry.N}";
                rows[key] = rows[key] with { Source = source, Voice = entry.Kind == Entry.Brief ? Voice.Person : rows[key].Voice };
                return;
            }
            var row = Item("act", $"taken/{entry.N}");
            acts[row.Id] = new(new(session.Id, name, call.Class, call.Door, call.Input, Catch.Seen))
            {
                About = new(Does(call.Class)), Result = entry, Seq = seq, Failed = call.End is not ActEnd.Done,
            };
            Work(acts[row.Id].Line(row) with { Source = source, Ended = at, State = call.End is null or ActEnd.Done ? null : Words.Status(call.End.Value) });
        }

        void Settle(ActId name, Func<Act, Act> end, Func<Row, Row>? also = null)
        {
            var row = Item("act", $"{name.Run}/{name.Turn}/{name.Id}");
            var act = acts[row.Id] = end(acts[row.Id]);
            Work((also ?? (r => r))(act.Line(row)));
        }

        switch (fact)
        {
            case F.Requested { Parent: { } parent } start when parent.Session == session.Id:
                // The act that started a helper runs until the helper's answer comes back.
                Settle(parent.Act, act => act with { Result = session.Entries[^1], Seq = seq },
                    row => row with { State = new("status.started"), Did = row.Did! with { Child = start.Session } });
                break;
            case F.Requested start:
                person = Talks(start);
                origin = start.Origin;
                break;
            case F.Branched branch:
                foreach (var along in branch.Lines) Take(session.EntryAt(along.N), $"session/{origin!.Session}/entry/{along.Source}");
                Line(New($"{id}/branch", "branch"));
                break;
            case F.Became:
                if (tidying is not null) break;
                if (Active(session))
                {
                    if (live is not null && rows[live].Ended is null) break;
                    var woken = Live();
                    rows[woken.Id] = woken with { State = new("status.opening"), Ended = null };
                }
                else if (live is not null && !session.Turning)
                {
                    // Nothing was opened for it, or what was opened never reached a turn.
                    if (rows[live] is { Children.Count: > 0 } idle) rows[live] = Touch(idle) with { State = new("status.notStarted"), Ended = at };
                    else
                    {
                        rows.Remove(live);
                        live = null;
                    }
                }
                break;
            case F.Opened opened:
                var hashes = opened.Hashes;
                Begin();
                Aside(Item("attempt", $"{opened.Attempt}", Words.Number("views.attempt", opened.Attempt)) with
                {
                    Evidence = evidence with { Attempt = opened, Resolved = opened.Resolved, ProfileHash = hashes?.ProfileHash, GivenHash = hashes?.GivenHash },
                });
                break;
            case F.RunOpening launch:
                var launching = Run(launch.Run);
                Begin();
                PutRun(launching with
                {
                    State = new("status.opening"),
                    Evidence = launching.Evidence with { AttemptNumber = launch.Attempt, Launches = [.. launching.Evidence.Launches ?? [], launch.Launch] },
                });
                break;
            case F.RunOpened opening:
                var openedRun = Run(opening.Run);
                Begin();
                PutRun(openedRun with { State = new("status.open"), Evidence = openedRun.Evidence with { Opening = opening } });
                break;
            case F.RunWaiting closing:
                PutRun(Run(closing.Run) with { Wait = Words.ExitWait });
                break;
            case F.RunClosed exit:
                var run = Run(exit.Run);
                run = run with { State = new("status.closed"), Evidence = run.Evidence with { Exit = exit } };
                // A process that dies, or that was lost under a turn, is part of what happened. Any other end is housekeeping.
                if (exit.Cause == RunCause.Death || exit.Cause == RunCause.Lost && last is not null
                    && rows[last].Evidence.End is { Reason: "cut" } cut && cut.Run == exit.Run) Raise(run);
                else PutRun(run);
                break;
            case F.TurnStarted turn:
                if (session.EntryAt(turn.Input).Kind is Entry.Brief or Entry.Message) input = $"{id}/entry/{turn.Input}";
                var started = tidying is null ? Live() : Turn(turn.Turn);
                spoken[started.Id] = voices.Now;
                if (tidying is not null) Under(tidying, started);
                rows[started.Id] = started with
                {
                    State = new("status.running"), Detail = Words.Reported(null), Since = at, Ended = null,
                    Evidence = evidence with { Turn = turn, Requested = session.Runs[^1].Cast },
                };
                break;
            case F.TurnRan observed:
                var reported = Turn(observed.Turn);
                spoken[reported.Id] = voices.Now;
                rows[reported.Id] = reported with { Detail = Words.Reported(session.Ran), Evidence = reported.Evidence with { Ran = session.Ran } };
                break;
            case F.Used used:
                var usage = Turn(used.Turn);
                rows[usage.Id] = usage with { Evidence = usage.Evidence with { Usage = used.Usage } };
                break;
            case F.TurnEnded end:
                var ended = Turn(end.Turn);
                var resultOfTurn = ended.Evidence with { End = end, Ran = end.Ran };
                var aside = under.ContainsKey(ended.Id);
                if (!aside && !order.Contains(ended.Id)) order.Add(ended.Id);
                spoken[ended.Id] = voices.Now;
                if (!aside) last = ended.Id;
                rows[ended.Id] = ended with
                {
                    State = resultOfTurn.EndReason, Detail = Words.Reported(end.Ran), Ended = at, Evidence = resultOfTurn,
                };
                live = null;
                break;
            // The model's summary of its own window is not addressed to anyone.
            case F.Streamed when session is not { Resident: true, Runs: [.., { Summary: not null }] }:
                Line(rows.TryGetValue(stream ??= $"{id}/stream/{seq}", out var draft) ? Touch(draft) : New(stream, "stream") with { Voice = Voice.Agent });
                spoken.TryAdd(stream, voices.Now);
                if (input is not null) answering[stream] = input;
                break;
            case F.Entered e:
                Enter(e.Entry, evidence with { OfferedTo = e.Turn });
                break;
            // The words change where they stand. What they were stays in the record.
            case F.Revised revised when rows.TryGetValue($"{id}/entry/{revised.Entry}", out var said):
                rows[said.Id] = Touch(said) with { Text = revised.Text, Evidence = said.Evidence with { Entry = Bare(session.EntryAt(revised.Entry)) } };
                break;
            case F.Advanced advanced when queued.Remove($"{id}/entry/{advanced.Entry}"):
                var ahead = session.Waiting.TakeWhile(n => n != advanced.Entry).Count(n => queued.Contains($"{id}/entry/{n}"));
                queued.Insert(Math.Min(ahead, queued.Count), $"{id}/entry/{advanced.Entry}");
                break;
            case F.ActIntended intent:
                var proposed = Item("act", $"{intent.Act.Run}/{intent.Act.Turn}/{intent.Act.Id}") with { State = new("status.pending"), Evidence = evidence with { IntentSeq = seq } };
                Work((acts[proposed.Id] = new(intent)).Line(proposed));
                break;
            case F.ActEnded outcome:
                // Starting a helper already delivered the child id. Its eventual return
                // is a separate input, and must appear just once in the conversation.
                var result = session.Entries[^1];
                if (result.Kind == Entry.Answer) Enter(result);
                Settle(outcome.Act, act => act with
                {
                    About = outcome.About ?? act.About, Failed = outcome.End != ActEnd.Done,
                    Result = act.Result ?? result, Seq = act.Result is null ? seq : act.Seq,
                }, row => row with
                {
                    // Done needs no word. What a line says of itself is what a reader should not miss.
                    State = outcome.End == ActEnd.Done ? null : Words.Status(outcome.End), Ended = at,
                    Evidence = row.Evidence with { Question = outcome.Question },
                });
                if (outcome.Question is { } question) questions[question] = $"{id}/act/{outcome.Act.Run}/{outcome.Act.Turn}/{outcome.Act.Id}";
                break;
            case F.CutOff cutOff:
                Settle(cutOff.Act, act => act with { Failed = true, Result = act.Result ?? session.Entries[^1], Seq = seq },
                    row => row with { State = new(cutOff.Unstarted ? "status.notStarted" : "status.cutoff"), Detail = cutOff.Unstarted ? null : new("views.unknown"), Ended = at });
                break;
            case F.QuestionSent sent:
                Work(Touch(rows[questions[sent.Question]]));
                break;
            case F.Answered answer:
                questions.Remove(answer.Question);
                Enter(answer.Input, evidence with { Answer = answer with { Input = Bare(answer.Input) }, Question = answer.Question });
                break;
            case F.AccountUsed reading:
                Aside(Limit("reading") with { Evidence = evidence with { Reading = reading } });
                break;
            case F.Limited hit:
                Line(Limit("hit") with { Until = hit.Resets, Evidence = evidence with { Hit = hit } });
                break;
            case F.Waiting waiting:
                Line(Limit("waiting") with { Wait = Words.Waiting(waiting), Until = waiting.Next, Evidence = evidence with { Waiting = waiting } });
                break;
            case F.Moved move:
                var moved = Limit(handover!.Kind) with { Detail = handover.Detail, Evidence = evidence with { Move = move } };
                if (move.Back is not null && moving is { } attempt && rows.TryGetValue(attempt.Id, out var original))
                    moved = moved with { Id = original.Id, Since = original.Since, First = original.First };
                Line(moved);
                if (!relayed.Contains(moved.Id)) relayed.Add(moved.Id);
                if (!move.InPlace) moving = move.Back is null ? (moved.Id, handover) : null;
                else
                {
                    // Nobody new is waited for. The run at work is the one that changed.
                    var adjusted = Run(session.Run);
                    PutRun(adjusted with { Evidence = adjusted.Evidence with { Opening = session.Runs[^1] } });
                }
                break;
            case F.LimitChanged policy:
                Line(Limit("policy") with { Evidence = evidence with { Policy = policy } });
                break;
            case F.Compacted compacted:
                Line(Item("compaction", $"{seq}") with { Evidence = evidence with { Compaction = compacted } });
                break;
            case F.CompactAsked:
                var asks = Item("compaction", $"{seq}");
                room = asks.Id;
                Line(asks);
                break;
            case F.Trimmed trim when session.AwaitsRoom && room is not null:
                rows[room] = Touch(rows[room]) with { Evidence = evidence with { Trim = trim } };
                break;
            case F.Trimmed trim:
                Line(Item("compaction", $"{seq}") with { Evidence = evidence with { Trim = trim } });
                break;
            case F.Malformed bad:
                Work(Item("diagnostic", $"{seq}") with { Text = bad.Raw, Evidence = evidence with { Diagnostic = bad } });
                break;
        }

        // The first report after a move names who took the work over; later turns change only their own rows.
        if (moving is { Move.To.Ran: true } taken && rows.TryGetValue(taken.Id, out var told))
        {
            moving = null;
            Line(Touch(told) with { Detail = taken.Move.Detail });
        }

        if (room is not null && rows[room] is var making && CompactionView.Next(making.Compaction, fact, session) is { } stage && stage != making.Compaction)
        {
            rows[room] = Touch(making) with { Compaction = stage, Words = stage.State, Ended = stage.Open ? null : at };
            // One that had to wait stands where it was done, after the turn it waited for.
            if (making.Compaction is not null && stage.Stage == CompactionStage.Running)
            {
                order.Remove(room);
                order.Add(room);
            }
        }

        void Raise(Row row)
        {
            if (under.Remove(row.Id, out var holder)) rows[holder] = rows[holder] with { Version = pos, Children = [.. rows[holder].Children.Where(c => c != row.Id)] };
            rows[row.Id] = row;
            if (!order.Contains(row.Id)) order.Add(row.Id);
        }

        if (stream is not null && session.Fragments.IsEmpty)
        {
            order.Remove(stream);
            rows.Remove(stream);
            spoken.Remove(stream);
            stream = null;
        }

        if (before is not null && (before.Waiting != session.Waiting || before.Offers != session.Offers))
        {
            var pending = PendingInput.States(session).ToDictionary(p => p.Number, p => p.State);
            var changed = fact is F.SteerReceipt receipt ? [receipt.Entry] : before.Waiting.Concat(before.OpenOffers).Union(pending.Keys);
            foreach (var n in changed)
            {
                if (!rows.TryGetValue($"{id}/entry/{n}", out var row)) continue;
                var waits = pending.TryGetValue(n, out var waiting);
                Words? state = session.Offers.GetValueOrDefault(n)?.Outcome switch
                {
                    OfferOutcome.Taken => new("status.steered"),
                    OfferOutcome.Unconfirmed => new("status.unconfirmed"),
                    _ when waits => waiting,
                    var outcome when session.Delivered.Contains(n) => new(outcome == OfferOutcome.Deferred ? "status.nextTurn" : "status.taken"),
                    _ => fact is F.Closed ? new("status.notDelivered") : fact is F.Unsaid ? new("status.unsaid") : null,
                };
                if (row.State != state) rows[row.Id] = Touch(row) with { State = state };
                // It reads where the agent took it, or where it stopped waiting.
                if (!waits && queued.Remove(row.Id)) order.Add(row.Id);
            }
        }

        // The last stretch grows until words or the end of its turn settle it.
        var grows = session.Turning && order.Count > 0 && rows[order[^1]].Kind == "work" ? order[^1] : null;
        if (grows != growing)
        {
            if (growing is not null) worked.Add(growing);
            if (grows is not null) worked.Add(grows);
            growing = grows;
        }
        foreach (var name in worked)
            foreach (var row in Stretch.Fold(rows[name], [.. rows[name].Children.Select(c => (rows[c], acts.GetValueOrDefault(c)))], name == growing, pos))
                rows[row.Id] = row;
    }
}
