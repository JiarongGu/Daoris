using System.Text.Json;
using Daoris.Configuration;
using Daoris.Kernel;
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

    public Row Header { get; private set; } = null!;
    public int Count => order.Count;

    public IEnumerable<Row> Tail(int count, Session session)
    {
        for (int i = Math.Max(0, order.Count - count); i < order.Count; i++)
        {
            var row = rows[order[i]];
            yield return row.Id == stream ? row with { Text = string.Concat(session.Fragments) } : row;
        }
    }

    public void Apply(Session? before, Session session, F fact, Read read, Func<long, Answer?> ending)
    {
        var (seq, _, at, message) = read.Message;
        var evidence = new Evidence(seq, message.Re);
        var id = $"session/{session.Id}";
        Row New(string key, string kind, Words? words = null) =>
            new(key, kind, read.Pos, words ?? new($"views.{kind}"), at, at, evidence);
        Row Touch(Row row) => row with
        {
            Version = read.Pos, At = at, Evidence = row.Evidence with { Seq = seq, Re = message.Re },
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
            return row with
            {
                Wait = session.ExitWait ? ExitWait : null,
                Evidence = row.Evidence with { Run = n },
            };
        }
        Row Turn(int n) => Item("turn", $"{n}", Words.Number("views.turn", n));
        Row Act(ActId act) => Item("act", $"{act.Run}/{act.Turn}/{act.Id}");
        Row Limit(string key) => Item("limit", $"{seq}", new($"views.limit.{key}"));

        if (before is null)
        {
            var start = (F.Requested)fact;
            Header = New(id, "session") with { Text = start.Brief, Evidence = evidence with { Request = start } };
        }
        var wait = session.Limits.Wait;
        Header = Header with
        {
            Version = read.Pos, At = at, Detail = new($"views.state.{session.State}"),
            Latest = session.Entries.FindLast(e => e.Reference is null)?.Text,
            State = session.State.ToString(),
            Wait = session.ExitWait ? ExitWait : wait is not null ? Waiting(wait) : null,
            Until = session.ExitWait ? null : wait?.Next,
            Evidence = Header.Evidence with
            {
                Seq = seq, Re = message.Re, Why = session.Why, Waiting = wait,
                Requested = session.Asked, AttemptNumber = session.Attempt,
                Opening = session.Resident ? session.Runs[^1] : null,
                Close = fact as F.Closed ?? Header.Evidence.Close,
            },
        };

        void EntryRow(Entry entry, Evidence? source = null)
        {
            var row = Item("entry", $"{entry.N}", new($"views.entry.{entry.Kind}")) with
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
                Put(helper with { State = "started", Evidence = helper.Evidence with { Child = start.Session, Entry = session.Entries[^1] } });
                break;
            case F.Opened opened:
                var hashes = opened.HelperHashes;
                if (hashes is null && message.Re is { } request && ending(request)?.Reply?.Message is { Kind: ConfigurationService.Prepared } reply)
                    hashes = JsonSerializer.Deserialize<AttemptHashes>(reply.Body, JsonSerializerOptions.Web);
                Put(Item("attempt", $"{opened.Attempt}", Words.Number("views.attempt", opened.Attempt)) with
                {
                    Evidence = evidence with { Attempt = opened, ProfileHash = hashes?.ProfileHash, GivenHash = hashes?.GivenHash },
                });
                break;
            case F.RunOpening launch:
                var launching = Run(launch.Run);
                Put(launching with
                {
                    State = "opening",
                    Evidence = launching.Evidence with { AttemptNumber = launch.Attempt, Launches = [.. launching.Evidence.Launches ?? [], launch.Launch] },
                });
                break;
            case F.RunOpened opening:
                var openedRun = Run(opening.Run);
                Put(openedRun with { State = "open", Evidence = openedRun.Evidence with { Opening = opening } });
                break;
            case F.RunWaiting closing:
                Put(Run(closing.Run));
                break;
            case F.RunClosed exit:
                var run = Run(exit.Run);
                Put(run with { State = "closed", Evidence = run.Evidence with { Exit = exit } });
                break;
            case F.TurnStarted turn:
                Put(Turn(turn.Turn) with
                {
                    State = "running", Detail = Unreported(null),
                    Evidence = evidence with { Turn = turn, Requested = session.Runs[^1].Cast },
                });
                break;
            case F.TurnRan observed:
                var ran = Turn(observed.Turn);
                Put(ran with { Detail = Unreported(session.Ran), Evidence = ran.Evidence with { Ran = session.Ran } });
                break;
            case F.Used used:
                var usage = Turn(used.Turn);
                Put(usage with { Evidence = usage.Evidence with { Usage = used.Usage } });
                break;
            case F.TurnEnded end:
                var ended = Turn(end.Turn);
                Put(ended with
                {
                    State = end.Reason, Detail = Unreported(end.Ran),
                    Evidence = ended.Evidence with { End = end, Ran = end.Ran },
                });
                break;
            case F.Streamed:
                var fragment = New(stream ??= $"{id}/stream/{seq}", "stream");
                Put(rows.TryGetValue(stream, out var previous) ? Touch(previous) : fragment);
                break;
            case F.Entered e:
                EntryRow(e.Entry, evidence with { OfferedTo = e.Turn, Work = e.Work });
                break;
            case F.ActIntended intent:
                Put(Act(intent.Act) with { State = "pending", Evidence = evidence with { Intent = intent, IntentSeq = seq } });
                break;
            case F.ActEnded outcome:
                var act = Act(outcome.Act);
                // Starting a helper already delivered the child id. Its eventual return
                // is a separate input, and must appear just once in the conversation.
                var result = session.Entries[^1];
                if (result.Kind == Entry.Answer) EntryRow(result);
                Put(act with
                {
                    State = outcome.End.ToString(),
                    Evidence = act.Evidence with { Entry = act.Evidence.Entry ?? result, Question = outcome.Question },
                });
                if (outcome.Question is { } question) questions[question] = act.Id;
                break;
            case F.CutOff cut:
                var lost = Act(cut.Act);
                Put(lost with { State = "cutoff", Detail = new("views.unknown"), Evidence = lost.Evidence with { Entry = session.Entries[^1] } });
                break;
            case F.QuestionSent sent:
                var asked = Touch(rows[questions[sent.Question]]);
                Put(asked with { Evidence = asked.Evidence with { Sent = sent } });
                break;
            case F.Answered answer:
                EntryRow(answer.Input, evidence with { Answer = answer, Question = answer.Question });
                break;
            case F.AccountUsed reading:
                Put(Limit("reading") with { Evidence = evidence with { Reading = reading } });
                break;
            case F.Limited hit:
                Put(Limit("hit") with { Until = hit.Resets, Evidence = evidence with { Hit = hit } });
                break;
            case F.Waiting waiting:
                Put(Limit("waiting") with { Wait = Waiting(waiting), Until = waiting.Next, Evidence = evidence with { Waiting = waiting } });
                break;
            case F.Moved move:
                Put(Limit("move") with { Evidence = evidence with { Move = move } });
                break;
            case F.LimitChanged policy:
                Put(Limit("policy") with { Evidence = evidence with { Policy = policy } });
                break;
            case F.Filled fill:
                var measured = Run(fill.Run);
                Put(measured with { Evidence = measured.Evidence with { Fill = fill } });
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

        // Only inputs pending on either side can change delivery. A trim can rewrite
        // Delivered later, but it cannot undo the original receipt.
        if (before is null || before.Waiting == session.Waiting && before.Offered == session.Offered) return;
        var queued = session.Waiting.ToHashSet();
        var offered = session.Offered.ToHashSet();
        foreach (var n in before.Waiting.Concat(before.Offered).Union(queued).Union(offered))
        {
            if (!rows.TryGetValue($"{id}/entry/{n}", out var row)) continue;
            var state = queued.Contains(n) ? "queued" : offered.Contains(n) ? "offered" : session.Delivered.Contains(n) ? "taken" : null;
            if (row.State != state) Put(Touch(row) with { State = state });
        }
    }

    static readonly Words ExitWait = new("state.waiting-for-exit");
    static Words? Unreported(Report.Ran? ran) => ran is { Model: not null, Effort: not null } ? null : new("views.unreported");
    static Words Waiting(F.Waiting wait) => new(wait.Probe ? "views.probe" : "views.reset");
}
