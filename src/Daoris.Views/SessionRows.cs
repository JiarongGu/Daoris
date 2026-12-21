using Daoris.Runtime;
using F = Daoris.Runtime.SessionFact;

namespace Daoris.Views;

/// <summary>One transcript in first appearance order. The runtime owns current state. These rows keep
/// what the person can inspect later, including evidence that drops out of the model window.</summary>
sealed class SessionRows
{
    readonly List<string> order = [];
    readonly Dictionary<string, Row> rows = [];
    readonly Dictionary<long, string> questions = [];
    string? stream;
    Session? current;
    // What last actually ran, and the move still waiting to learn what runs after it.
    Report.Ran? ran;
    (string Id, string From)? moving;
    public SessionOutputs Outputs { get; } = new();

    public int Count => order.Count;
    public int Through(string? anchor)
    {
        var index = anchor is null ? -1 : order.IndexOf(anchor);
        return index < 0 ? 0 : Count - index;
    }

    public IEnumerable<Row> Tail(int count)
    {
        for (int i = Math.Max(0, order.Count - count); i < order.Count; i++)
        {
            var row = rows[order[i]];
            yield return row.Id == stream ? row with { Text = string.Concat(current!.Fragments) } : row;
        }
    }

    // The maker and model as run when reported, else as cast: "claude · claude-opus-5-5".
    static string Model(Report.Ran? ran, Daoris.Configuration.Cast? cast) =>
        string.Join(" · ", new[] { ran?.Provider ?? cast?.Provider, ran?.Model ?? cast?.Model }.Where(s => !string.IsNullOrWhiteSpace(s)));

    static Words Moving(string key, string from, string to) => new(key, new Dictionary<string, string> { ["from"] = from, ["to"] = to });

    public void Apply(Observation read)
    {
        var (fact, _, seq, re, at) = read;
        var before = current;
        var session = current = Session.Fold(before, fact, seq);
        Outputs.Observe(fact, before, session, seq, at);
        var evidence = new Evidence(seq, re);
        var id = $"session/{session.Id}";
        Row New(string key, string kind, Words? words = null) =>
            new(key, kind, read.Pos, words ?? new($"views.{kind}"), at, at, evidence);
        Row Touch(Row row) => row with
        {
            Version = read.Pos, At = at, Evidence = row.Evidence with { Seq = seq, Re = re },
        };
        Row Item(string kind, string key, Words? words = null)
        {
            var name = $"{id}/{kind}/{key}";
            return rows.TryGetValue(name, out var row) ? Touch(row) : New(name, kind, words);
        }
        void Put(Row row)
        {
            if (!rows.ContainsKey(row.Id)) order.Add(row.Id);
            rows[row.Id] = row;
        }
        Row Run(int n)
        {
            var row = Item("run", $"{n}", Words.Number("views.run", n));
            return row with { Evidence = row.Evidence with { Run = n } };
        }
        Row Turn(int n) => Item("turn", $"{n}", Words.Number("views.turn", n));
        Row Act(ActId act) => Item("act", $"{act.Run}/{act.Turn}/{act.Id}");
        Row Limit(string key) => Item("limit", $"{seq}", new($"views.limit.{key}"));

        if (before?.ExitWaitRun is { } prior && prior != session.ExitWaitRun)
            Put(Run(prior) with { Wait = null });
        if (before?.Run == session.Run && before.Measurement != session.Measurement)
        {
            var measured = Run(session.Run);
            Put(measured with { Evidence = measured.Evidence with { Fill = session.Measurement } });
        }

        // The first report after a move names who took the work over; later turns change only their own rows.
        void Ran(Report.Ran observed)
        {
            ran = observed;
            if (moving is not { } move || !rows.TryGetValue(move.Id, out var row)) return;
            moving = null;
            Put(Touch(row) with { Detail = Moving("views.move.ran", move.From, Model(observed, null)) });
        }

        void EntryRow(Entry entry, Evidence? source = null)
        {
            var row = Item("entry", $"{entry.N}", Words.Author(entry.Kind, entry.From, entry.Seat)) with
            {
                Text = entry.Text, Evidence = (source ?? evidence) with { Entry = entry },
            };
            if (stream is not null && session.Fragments.IsEmpty)
            {
                order[order.LastIndexOf(stream)] = row.Id;
                rows[row.Id] = row with { Since = rows[stream].Since };
                rows.Remove(stream);
                stream = null;
            }
            else Put(row);
        }

        switch (fact)
        {
            case F.Requested { Parent: { } parent } start when parent.Session == session.Id:
                var helper = Act(parent.Act);
                Put(helper with { State = new("status.started"), Evidence = helper.Evidence with { Child = start.Session, Entry = session.Entries[^1] } });
                break;
            case F.Opened opened:
                var hashes = opened.Hashes;
                Put(Item("attempt", $"{opened.Attempt}", Words.Number("views.attempt", opened.Attempt)) with
                {
                    Evidence = evidence with { Attempt = opened, Resolved = opened.Resolved, ProfileHash = hashes?.ProfileHash, GivenHash = hashes?.GivenHash },
                });
                break;
            case F.RunOpening launch:
                var launching = Run(launch.Run);
                Put(launching with
                {
                    State = new("status.opening"),
                    Evidence = launching.Evidence with { AttemptNumber = launch.Attempt, Launches = [.. launching.Evidence.Launches ?? [], launch.Launch] },
                });
                break;
            case F.RunOpened opening:
                var openedRun = Run(opening.Run);
                Put(openedRun with { State = new("status.open"), Evidence = openedRun.Evidence with { Opening = opening } });
                break;
            case F.RunWaiting closing:
                Put(Run(closing.Run) with { Wait = Words.ExitWait });
                break;
            case F.RunClosed exit:
                var run = Run(exit.Run);
                Put(run with { State = new("status.closed"), Evidence = run.Evidence with { Exit = exit } });
                break;
            case F.TurnStarted turn:
                Put(Turn(turn.Turn) with
                {
                    State = new("status.running"), Detail = Words.Reported(null),
                    Evidence = evidence with { Turn = turn, Requested = session.Runs[^1].Cast },
                });
                break;
            case F.TurnRan observed:
                var reported = Turn(observed.Turn);
                Put(reported with { Detail = Words.Reported(session.Ran), Evidence = reported.Evidence with { Ran = session.Ran } });
                Ran(observed.Ran);
                break;
            case F.Used used:
                var usage = Turn(used.Turn);
                Put(usage with { Evidence = usage.Evidence with { Usage = used.Usage } });
                break;
            case F.TurnEnded end:
                var ended = Turn(end.Turn);
                var resultOfTurn = ended.Evidence with { End = end, Ran = end.Ran };
                Put(ended with
                {
                    State = resultOfTurn.EndReason,
                    Detail = Words.Reported(end.Ran),
                    Evidence = resultOfTurn,
                });
                if (end.Ran is { } last) Ran(last);
                break;
            case F.Streamed:
                var fragment = New(stream ??= $"{id}/stream/{seq}", "stream");
                Put(rows.TryGetValue(stream, out var previous) ? Touch(previous) : fragment);
                break;
            case F.Entered e:
                EntryRow(e.Entry, evidence with { OfferedTo = e.Turn });
                break;
            case F.ActIntended intent:
                if (intent.Files is { } files) intent = intent with { Files = [.. files.Select(f => f.RelativeTo(session.Folder))] };
                Put(Act(intent.Act) with { State = new("status.pending"), Evidence = evidence with { Intent = intent, IntentSeq = seq } });
                break;
            case F.ActEnded outcome:
                var act = Act(outcome.Act);
                // Starting a helper already delivered the child id. Its eventual return
                // is a separate input, and must appear just once in the conversation.
                var result = session.Entries[^1];
                if (result.Kind == Entry.Answer) EntryRow(result);
                Put(act with
                {
                    State = Words.Status(outcome.End),
                    Evidence = act.Evidence with { Entry = act.Evidence.Entry ?? result, Question = outcome.Question },
                });
                if (outcome.Question is { } question) questions[question] = act.Id;
                break;
            case F.CutOff cut:
                var lost = Act(cut.Act);
                Put(lost with { State = new("status.cutoff"), Detail = new("views.unknown"), Evidence = lost.Evidence with { Entry = session.Entries[^1] } });
                break;
            case F.QuestionSent sent:
                Put(Touch(rows[questions[sent.Question]]));
                break;
            case F.Answered answer:
                questions.Remove(answer.Question);
                EntryRow(answer.Input, evidence with { Answer = answer, Question = answer.Question });
                break;
            case F.AccountUsed reading:
                Put(Limit("reading") with { Evidence = evidence with { Reading = reading } });
                break;
            case F.Limited hit:
                Put(Limit("hit") with { Until = hit.Resets, Evidence = evidence with { Hit = hit } });
                break;
            case F.Waiting waiting:
                Put(Limit("waiting") with { Wait = Words.Waiting(waiting), Until = waiting.Next, Evidence = evidence with { Waiting = waiting } });
                break;
            case F.Moved move:
                // A hand-over that could not be prepared returns to the cast it left, saying why.
                var from = Model(ran, move.From);
                var moved = Limit(move.Back is not null ? "back" : move.ByPerson ? "handover" : move.ByAgent ? "agent" : "move") with
                {
                    Detail = move.Back is { } why ? new("views.move.back", new Dictionary<string, string> { ["why"] = why, ["to"] = Model(null, move.To) })
                        : Moving("views.move.opening", from, Model(null, move.To)),
                    Evidence = evidence with { Move = move },
                };
                if (move.Back is not null && moving is { } attempt && rows.TryGetValue(attempt.Id, out var original))
                    moved = moved with { Id = original.Id, Since = original.Since };
                Put(moved);
                moving = move.Back is null ? (moved.Id, from) : null;
                break;
            case F.LimitChanged policy:
                Put(Limit("policy") with { Evidence = evidence with { Policy = policy } });
                break;
            case F.Compacted compacted:
                Put(Item("compaction", $"{seq}") with { Evidence = evidence with { Compaction = compacted } });
                break;
            case F.Trimmed trim:
                Put(Item("compaction", $"{seq}") with { Evidence = evidence with { Trim = trim } });
                break;
            case F.Malformed bad:
                Put(Item("diagnostic", $"{seq}") with { Text = bad.Raw, Evidence = evidence with { Diagnostic = bad } });
                break;
        }

        if (stream is not null && session.Fragments.IsEmpty)
        {
            order.Remove(stream);
            rows.Remove(stream);
            stream = null;
        }

        if (before is null || before.Waiting == session.Waiting && before.Offers == session.Offers) return;
        var pending = PendingInput.States(session).ToDictionary(p => p.Number, p => p.State);
        var changed = fact is F.SteerReceipt receipt ? [receipt.Entry] : before.Waiting.Concat(before.OpenOffers).Union(pending.Keys);
        foreach (var n in changed)
        {
            if (!rows.TryGetValue($"{id}/entry/{n}", out var row)) continue;
            Words? state = session.Offers.GetValueOrDefault(n)?.Outcome switch
            {
                OfferOutcome.Taken => new("status.steered"),
                OfferOutcome.Unconfirmed => new("status.unconfirmed"),
                _ when pending.TryGetValue(n, out var waiting) => waiting,
                var outcome when session.Delivered.Contains(n) => new(outcome == OfferOutcome.Deferred ? "status.nextTurn" : "status.taken"),
                _ => fact is F.Closed ? new("status.notDelivered") : null,
            };
            if (row.State != state) Put(Touch(row) with { State = state });
        }
    }
}
