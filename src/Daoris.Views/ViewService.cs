using System.Collections.Immutable;
using System.Text.Json;
using Daoris.Admission;
using Daoris.Configuration;
using Daoris.Copies;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Daoris.Work;

namespace Daoris.Views;

/// <summary>A from-start watch. Row receives the same watch in replay and live order. CaughtUp marks the last
/// position covered by replay, even when no row of these kinds was at that position.</summary>
public sealed record RecordWatch(IEnumerable<string> Kinds, Action<Read> Row, Action<long> CaughtUp);

readonly record struct Observation(SessionFact Fact, long Pos, long Seq, long? Re, DateTimeOffset At);

/// <summary>Single-use for one window watch. After a reader fault or stop, replay into a
/// fresh service. A snapshot sees a whole step, including both sessions when a helper starts.</summary>
public sealed class ViewService : IDisposable
{
    readonly Lock gate = new();
    readonly TaskCompletionSource<long> ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public delegate IEnumerable<(long Pos, Stored Message)> Broadcasts(string subject, string links, long through);
    readonly Broadcasts record;
    readonly Dictionary<string, SessionHeader> headers = [];
    readonly Dictionary<string, List<SessionHeader>> awaitingTitle = [];
    readonly Dictionary<string, int> cards = [];
    readonly Dictionary<string, RoomWait> waiting = [];
    readonly LinkedList<string> recent = [];
    readonly HashSet<SessionHeader> dirty = [];
    string[]? order;
    string selected = "home", groupBy = "attention";
    SessionRows? transcript;
    readonly PermissionReceipts receipts = new();
    readonly Board board = new();
    readonly MapRows map = new();
    ImmutableDictionary<string, Row> tasks = ImmutableDictionary<string, Row>.Empty;
    readonly Dictionary<string, TaskCompletionSource> openings = [];
    readonly Dictionary<string, IReadOnlyList<string>> retrospectives = [];
    readonly Dictionary<string, string> assignments = [];
    Row? settings;
    string? revision;
    readonly HashSet<string> switchWarnings = [];
    string? starterNote;
    OpenRequest? shown;
    Dictionary<string, Row> sent = [];
    TaskCompletionSource changed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    long position, painted, seq;
    DateTimeOffset at;

    readonly AccountRows accounts;
    readonly TurnUsage usage = new();
    readonly ILookup<string, DisplaySource> sources;
    readonly Dictionary<string, Row> panels = [];
    readonly Dictionary<string, TerminalRow> terminals = [];
    readonly TimeProvider time;
    bool closed;

    /// <summary>How long a working session waiting on nothing stays silent before its row says so.</summary>
    public static readonly TimeSpan QuietAfter = TimeSpan.FromMinutes(10);
    // One timer for the next visible change without a record write. A restart uses the
    // recorded progress times, and neither silence nor an account reset stops a session.
    ITimer? timer;
    DateTimeOffset? due;

    public ViewService(Broadcasts record, TimeProvider? clock = null, IEnumerable<DisplaySource>? displays = null)
    {
        time = clock ?? TimeProvider.System;
        accounts = new(time, Schedule);
        this.record = record;
        sources = (displays ?? []).SelectMany(d => d.Kinds.Distinct().Select(kind => (kind, d))).ToLookup(p => p.kind, p => p.d);
        Watch = new([.. sources.Select(group => group.Key), .. SessionFact.Watched, .. PermissionReceipts.Watched, .. Board.Watched, .. Board.OfferFacts, .. Map.RepositoryMap.Watched,
            ConfigurationService.Rejected, WindowAsks.Navigation], Apply, CaughtUp);
    }

    SessionHeader? Header(string row) => row.StartsWith("session/", StringComparison.Ordinal) ? headers.GetValueOrDefault(row[8..]) : null;

    // A take can precede its session during replay. Only the last card to
    // close restores the composer, even if no record fact changed the row.
    public void Card(string session, bool open)
    {
        lock (gate)
        {
            var count = cards.GetValueOrDefault(session) + (open ? 1 : -1);
            if (count == 0) cards.Remove(session);
            else cards[session] = count;
            if (count != (open ? 1 : 0) || !headers.TryGetValue(session, out var header)) return;
            header.Cover(open);
            dirty.Add(header);
            if (shown is not null) changed.TrySetResult();
        }
    }

    public Message? Navigation(PressRequest press, bool retry = false)
    {
        lock (gate) return NavigationEdit.From(press, Header(press.Row)?.Navigation, retry);
    }

    // Query the same projection used by Open and Paint without changing the
    // watched place. Work rechecks the tree at commit if a change races us.
    public string? Unavailable(PressRequest press)
    {
        const string stale = "views.stale";
        var (id, version, verb, _, _) = press;
        lock (gate)
        {
            if (SessionActs.Kind(verb) is not null && id.StartsWith("session/", StringComparison.Ordinal))
                return Header(id)?.Row.Acts.Contains(verb) == true ? null : stale;
            if (id.StartsWith("task/", StringComparison.Ordinal))
            {
                if (!tasks.TryGetValue(id, out var row)) return stale;
                var task = row.Task!;
                if (verb == "record")
                {
                    if ((press.Field("repository") ?? "") != task.Repository) return stale;
                    var revision = press.Field("cursor") is null ? task.Revision : task.Bookmark?.Revision ?? task.Revision;
                    return version == revision ? null : "tasks.changed";
                }
                if ((verb is "land" or "abandon" || Board.Steering.Contains(verb)) && version != task.Revision)
                    return "tasks.changed";
                if (!WithControls(row).Acts.Contains(verb)) return stale;
                if (task.Steering.FirstOrDefault(s => s.Action == verb) is { } offer)
                {
                    var tree = press.Value("subtree") is { ValueKind: JsonValueKind.True };
                    if (tree ? row.Children.Count == 0 : !offer.Single) return stale;
                }
            }
            if (id.StartsWith("requirements/", StringComparison.Ordinal))
                return tasks.GetValueOrDefault(id[13..])?.Task is { Pin: null } target &&
                    press.Field("repository") == target.Repository && press.Field("folder") == target.Folder &&
                    press.Field("branch") == target.Branch ? null : stale;
            if (id.StartsWith("map/", StringComparison.Ordinal))
            {
                var row = map.Rows(shown?.Pages).FirstOrDefault(r => r.Id == id);
                if (row is null || !row.Acts.Contains(verb)) return stale;
                if (row.Dependency?.Edge is { } edge)
                    return press.Field("repository") == edge.Consumer && press.Field("provider") == edge.Provider &&
                        press.Field("kind") == edge.Surface.Kind && press.Field("key") == edge.Surface.Key ? null : stale;
                return press.Field("repository") == row.Text ? null : stale;
            }
            if (id == "accounts" && accounts.Row?.Acts.Contains(verb) != true) return stale;
            if (id == "settings" && settings?.Acts.Contains(verb) != true) return stale;
            return null;
        }
    }

    public DraftImpact? Preview(string repository, string? workspace, string brief)
    {
        lock (gate) return map.Preview(repository, workspace, brief);
    }

    public PaneView? Inspect(string row, CopyRead read, long? observation = null, string? home = null)
    {
        Row? assigned;
        ImmutableDictionary<string, Row> snapshot;
        IReadOnlyList<PlanStep> steps;
        long version;
        lock (gate)
        {
            if (shown?.Place != row || transcript is null || Header(row)?.Row.Evidence.Request is not { } source) return null;
            var outputs = transcript.Outputs;
            if (read.Mode == "index") return new(PaneView.Index(outputs, read));
            if (read.Mode == "artifact")
                return PaneView.Artifact(long.TryParse(read.Path, out var seq) ? outputs.Result(seq) : null, read, home);
            if (read.Mode is not ("plan" or "file" or "changes" or "committed" or "preview"))
                return new(PressReply.Denied("views.invalid"));
            var root = source;
            while (root.Parent is { } parent && headers[parent.Session].Row.Evidence.Request is { } start) root = start;
            var task = root.Task is { } key ? $"task/{key}" : assignments.GetValueOrDefault($"session/{root.Session}");
            assigned = task is null ? null : tasks.GetValueOrDefault(task);
            if (read.Mode != "plan")
                return new(Browse: new(source.Folder, root.Lease, root.FolderIdentity, assigned?.Task?.Branch, read),
                    Observed: outputs.ReadAt(read.Path, observation));
            // Take the current rows by reference. Only a plan walks them, outside the watch.
            (snapshot, steps, version) = (tasks, outputs.Steps, outputs.PlanVersion);
        }
        return new(PaneView.Plan(snapshot, assigned, steps, version, read.Stamp));
    }

    SessionRows Transcript(string id)
    {
        var rows = new SessionRows();
        foreach (var (pos, stored) in record(id, RuntimeProtocol.Requested, position))
        {
            if (!SessionFact.Watched.Contains(stored.Message.Kind)) continue;
            var fact = SessionFact.Read(stored.Message);
            if (fact.Session == id || fact is SessionFact.Requested start && start.Parent?.Session == id)
                rows.Apply(new(fact, pos, stored.Seq, stored.Message.Re, stored.At));
        }
        return rows;
    }

    public RecordWatch Watch { get; }
    public Task<long> Ready => ready.Task;

    public void Dispose()
    {
        lock (gate)
        {
            closed = true;
            timer?.Dispose();
        }
    }

    public void Accounts(IReadOnlyList<ProviderReading> readings)
    {
        lock (gate)
        {
            accounts.Update(readings);
            if (shown is not null) changed.TrySetResult();
        }
    }

    TerminalRow Terminal(string id) => terminals.TryGetValue(id, out var row) ? row : terminals[id] = new();

    public void Command(CommandUpdate update)
    {
        lock (gate)
        {
            if (closed) return;
            Terminal(update.Session).Apply(update, time.GetUtcNow());
            if (shown?.Place == $"session/{update.Session}") changed.TrySetResult();
        }
    }

    // Recovery can ask for room before the watch reaches the session's request.
    public void Room(string session, RoomWait? reason)
    {
        lock (gate)
        {
            if (reason is null) waiting.Remove(session);
            else waiting[session] = reason;
            if (!headers.TryGetValue(session, out var header) || !header.RefreshRoom()) return;
            dirty.Add(header);
            if (shown is not null) changed.TrySetResult();
        }
    }

    void CaughtUp(long through)
    {
        lock (gate)
        {
            position = through;
            ready.SetResult(through);
            Sweep();
        }
    }

    void Sweep()
    {
        var now = time.GetUtcNow();
        due = null;
        var refresh = accounts.NextRefresh <= now;
        if (refresh) accounts.Refresh();
        else Schedule(accounts.NextRefresh);
        foreach (var header in headers.Values)
        {
            if (header.Tick(now))
            {
                dirty.Add(header);
                refresh = true;
            }
            Schedule(header.QuietDue);
        }
        if (refresh && shown is not null) changed.TrySetResult();
    }

    void Schedule(DateTimeOffset? next)
    {
        if (next is null || due <= next || closed) return;
        due = next;
        timer ??= time.CreateTimer(_ =>
        {
            lock (gate) if (!closed) Sweep();
        }, null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        var wait = (next.Value - time.GetUtcNow()).TotalMilliseconds;
        timer.Change(TimeSpan.FromMilliseconds(Math.Clamp(wait, 1, int.MaxValue)), Timeout.InfiniteTimeSpan);
    }

    void Apply(Read read)
    {
        lock (gate)
        {
            if (read.Pos <= position) return;
            position = read.Pos;
            at = read.Message.At;
            foreach (var source in sources[read.Message.Message.Kind])
            {
                var id = $"panel/{source.Id}";
                var prior = panels.GetValueOrDefault(id);
                var panel = source.Apply(prior?.Panel, read);
                if (panel == prior?.Panel) continue;
                if (panel is null) panels.Remove(id);
                else panels[id] = new(id, "panel", position, new("views.panel"), prior?.Since ?? at, at,
                    new(read.Message.Seq, read.Message.Message.Re)) { Panel = panel };
                if (shown is not null) changed.TrySetResult();
            }
            if (read.Message.Message is { Kind: WindowAsks.Navigation } navigation)
            {
                var edit = JsonSerializer.Deserialize<NavigationEdit>(navigation.Body, Messages.Json)!;
                if (edit.Verb == "select") selected = navigation.Subject;
                else if (edit.Verb == "groupBy") groupBy = edit.Text!;
                else if (edit.Visit is { } visit && tasks.TryGetValue(navigation.Subject, out var row))
                {
                    var task = row.Task!;
                    PutTask(row with { Version = TaskVersion(row.Id),
                        Task = task with { Bookmark = HistoryBookmark.Apply(task.Bookmark, edit.Position, visit) } });
                }
                else if (Header(navigation.Subject) is { } header)
                {
                    header.Edit(edit, position);
                    dirty.Add(header);
                }
                if (shown is not null) changed.TrySetResult();
                return;
            }
            var message = read.Message.Message;
            if (message.Kind is ConfigurationService.Loaded or ConfigurationService.Changed or ConfigurationService.Rejected)
            {
                // Startup repeats the listing. Preserve the original evidence
                // for an unchanged revision just as Map does for registrations.
                var body = message.Kind == ConfigurationService.Rejected ? default : JsonElement.Parse(message.Body);
                if (body.ValueKind == JsonValueKind.Object)
                {
                    var failures = body.TryGetProperty("switchFailures", out var failed) ? failed.Deserialize<SwitchFailure[]>(Messages.Json)! : [];
                    switchWarnings.Clear();
                    switchWarnings.UnionWith(failures.Select(f => f.Reason));
                    receipts.Settings(read, body, failures);
                    // The starter roles' copy (note 56 G) is told as a cause; the row keeps what it said until the next one.
                    if (body.TryGetProperty("cause", out var cause) && cause.ValueKind == JsonValueKind.Object
                        && cause.TryGetProperty("is", out var kind) && kind.GetString() == "starter")
                    {
                        string[] Names(string key) => cause.TryGetProperty(key, out var list) ? [.. list.EnumerateArray().Select(n => n.GetString()!)] : [];
                        var file = cause.TryGetProperty("file", out var path) ? path.GetString() : null;
                        starterNote = Names("templates") is { Length: > 0 } copied ? $"Starter roles {string.Join(", ", copied)} copied into {file}."
                            : $"Starter roles {string.Join(", ", Names("unfilled"))} not copied: {(cause.TryGetProperty("reason", out var why) ? why.GetString() : "no cast can be filled")}.";
                    }
                }
                else if (message.Attrs["switch"] is Value.Text("failed") && message.Text is { } warning)
                    switchWarnings.Add(warning);
                var current = body.ValueKind == JsonValueKind.Object && body.TryGetProperty("revision", out var hash) ? hash.GetString() : null;
                if (current is null || current != revision || message.Kind != ConfigurationService.Loaded || settings?.Text is not null)
                {
                    revision = current;
                    var warnings = switchWarnings.Append(message.Text).Append(starterNote).OfType<string>().Distinct();
                    settings = new("settings", "settings", position, new("views.settings"), settings?.Since ?? at, at,
                        new(read.Message.Seq, message.Re)) { Acts = ["read", "write"], Text = switchWarnings.Count == 0 && starterNote is null ? message.Text : string.Join("\n", warnings) };
                    if (shown is not null) changed.TrySetResult();
                }
                if (message.Kind == ConfigurationService.Rejected) return;
            }
            if (Map.RepositoryMap.Watched.Contains(message.Kind))
            {
                if (map.Apply(read) && shown?.Place == "home") changed.TrySetResult();
                return;
            }
            if (Board.OfferFacts.Contains(message.Kind))
            {
                board.ObserveOffer(read.Message);
                return;
            }
            if (Board.Watched.Contains(read.Message.Message.Kind))
            {
                if (message.Kind == WorkService.Learned) lessonRows.Clear();
                ApplyTask(read.Message, board.Fold(message, read.Message.Seq));
                if (shown is not null) changed.TrySetResult();
                return;
            }
            if (PermissionReceipts.Watched.Contains(read.Message.Message.Kind))
            {
                if ((receipts.Fold(read) || message.Kind == ConfigurationService.Ask && assignments.Count > 0)
                    && shown is not null) changed.TrySetResult();
                return;
            }
            if (!SessionFact.Watched.Contains(message.Kind)) return;
            var fact = SessionFact.Read(read.Message.Message);
            if (board.Observe(fact, read.Message.Seq) is { } observedTask)
            {
                if (fact is SessionFact.Entered) ApplyTask(read.Message, observedTask);
                else if (fact is SessionFact.TurnStarted or SessionFact.Taken)
                    headers[fact.Session].WaitForTasks(board.WaitingOnTeam(observedTask));
                else RefreshControls(observedTask);
            }
            var observation = new Observation(fact, position, read.Message.Seq, read.Message.Message.Re, at);
            void Update(string id)
            {
                if (!headers.TryGetValue(id, out var header))
                {
                    var start = (SessionFact.Requested)fact;
                    headers[id] = header = new(start, read.Message.At, waiting);
                    if (cards.ContainsKey(id)) header.Cover(true);
                    if (start.Task is { } key)
                    {
                        if (tasks.TryGetValue($"task/{key}", out var task)) header.SetTaskTitle(task.Text);
                        else
                        {
                            if (!awaitingTitle.TryGetValue(key, out var list)) awaitingTitle[key] = list = [];
                            list.Add(header);
                        }
                    }
                }
                header.Observe(observation);
                header.Tick(time.GetUtcNow());
                Schedule(header.QuietDue);
                dirty.Add(header);
                if (recent.First != header.Link)
                {
                    if (header.Link.List != null) recent.Remove(header.Link);
                    recent.AddFirst(header.Link);
                    order = null;
                }
                if (shown?.Place == $"session/{id}")
                    transcript!.Apply(observation);
            }
            Update(fact.Session);
            if (fact is SessionFact.RunOpened run && run.Sent.Any(span => span.First == 1))
                Received(headers[fact.Session].Current);
            if (fact is SessionFact.Used or SessionFact.TurnEnded)
                usage.Apply(headers[fact.Session].Current, observation);
            if (fact is SessionFact.AccountUsed or SessionFact.TurnEnded)
                accounts.Apply(headers[fact.Session].Current, fact, at);
            if (fact is SessionFact.Requested { Parent: { } parent }) Update(parent.Session);
            if (shown is not null) changed.TrySetResult();
        }
    }

    Row PutTask(Row row)
    {
        tasks = tasks.SetItem(row.Id, row);
        return row;
    }

    // Open and staff can press Claim as soon as Open returns. The Work
    // reply and the window's watch race after the same commit.
    public Task TaskAvailable(string task)
    {
        var id = $"task/{task}";
        lock (gate)
        {
            if (tasks.ContainsKey(id)) return Task.CompletedTask;
            if (!openings.TryGetValue(id, out var waiting))
                openings[id] = waiting = new(TaskCreationOptions.RunContinuationsAsynchronously);
            return waiting.Task;
        }
    }

    void ApplyTask(Stored fact, BoardItem task)
    {
        if (task.Version != fact.Seq) return;
        var id = $"task/{task.Id}";
        var prior = tasks.GetValueOrDefault(id);
        if (prior is null && task.Retrospective?.Task is { } source)
            retrospectives[source] = [id, .. retrospectives.GetValueOrDefault(source) ?? []];
        if (task.Holder is { } session)
        {
            assignments[$"session/{session}"] = id;
            // A wake and its offer share a commit. Keep the wait until the writer consumes the input.
            if (headers.TryGetValue(session, out var header) && !task.WaitingFor.IsEmpty && header.WaitForTasks(true))
                dirty.Add(header);
        }
        string Name(string key) => $"{board[key].Title} (#{key})";
        PutTask(new(id, "task", position, new("views.board"), prior?.Since ?? at, at, new(fact.Seq, fact.Message.Re))
        {
            Children = prior?.Children ?? [],
            Text = Name(task.Id),
            State = new($"views.task.{task.DisplayState}"),
            Detail = task.Holder is { } holder ? Words.Author(Entry.Message, RuntimeProtocol.SessionPrefix + holder) : null,
            Task = BoardTask.Of(task,
                task.After is { } after ? new("views.task.after", new Dictionary<string, string> { ["task"] = Name(after) }) : null)
                with { Bookmark = prior?.Task?.Bookmark, Blockers = Blockers(task) },
        });
        if (awaitingTitle.Remove(task.Id, out var early))
            foreach (var header in early)
            {
                header.SetTaskTitle(Name(task.Id));
                dirty.Add(header);
            }
        RefreshControls(task);
        if (openings.Remove(id, out var opening)) opening.TrySetResult();
    }

    // Capacity can change without a record write. Its paint must outrank the
    // last one, while the revision sent back to Work stays on the record.
    long TaskVersion(string id) => Math.Max(position, (sent.GetValueOrDefault(id)?.Version ?? 0) + 1);

    void RefreshControls(BoardItem task)
    {
        for (BoardItem? item = task; item != null; item = item.Parent is { } p ? board[p] : null)
        {
            var row = tasks[$"task/{item.Id}"];
            PutTask(row with
            {
                Children = [.. item.Children.Select(child => $"task/{child}")],
                Version = TaskVersion(row.Id), At = at,
                Task = row.Task! with { Revision = item.Version, Steering = [.. board.Choices(item)] },
            });
        }
    }

    BoardBlocker[] Blockers(BoardItem item)
    {
        var header = item.LastSession is { } id ? headers.GetValueOrDefault(id) : null;
        return Board.Blockers(item, header?.Row.Evidence.Close?.Failed)
            .Select(BoardBlocker.Of)
            .Concat(header is not null && item.Holder is not null ? header.Blockers(receipts.OpenFor(header.Current.Id)) : []).ToArray();
    }

    readonly Dictionary<string, string[]> recipients = [];
    readonly Dictionary<(string? Workspace, string Repository, string Role), BoardLesson[]> lessonRows = [];

    // A preparation can sit in the queue and never reach a driver. Entry 1 is the pin.
    void Received(Session session)
    {
        var id = $"session/{session.Id}";
        foreach (var lesson in session.Lessons)
        {
            var sent = recipients.GetValueOrDefault(lesson.Id) ?? [];
            if (sent.Contains(id)) continue;
            recipients[lesson.Id] = [.. sent, id];
            lessonRows.Clear();
        }
    }

    IReadOnlyList<BoardLesson> Lessons(BoardItem item)
    {
        if (board.Lessons.Count == 0) return [];
        var key = (item.Workspace, item.Repository, item.Role);
        if (!lessonRows.TryGetValue(key, out var result))
            lessonRows[key] = result = BoardLesson.For(item, board.Lessons, recipients);
        return result;
    }

    Row WithControls(Row row)
    {
        var item = board[row.Id[5..]];
        var blockers = Blockers(item);
        var targets = board.Targets(item);
        var task = row.Task!;
        var reviews = retrospectives.GetValueOrDefault(item.Id) ?? task.Retrospectives;
        var proposal = item.Retrospective is null ? null : tasks.GetValueOrDefault($"task/{WorkService.ProposalId(item)}")?.Id;
        var impact = map.Impact(item, task.Impact);
        string[] actions = [.. board.Actions(item), "learn", .. task.Steering.Select(s => s.Action)];
        var lessons = Lessons(item);
        if (task.Retrospectives == reviews && task.Proposal == proposal && impact == task.Impact && row.Acts.SequenceEqual(actions) &&
            task.Blockers.SequenceEqual(blockers) && task.Targets.SequenceEqual(targets) &&
            BoardLesson.Same(lessons, task.Lessons)) return row;
        return PutTask(row with
        {
            Version = TaskVersion(row.Id), Task = task with
                { Blockers = blockers, Targets = targets, Proposal = proposal, Retrospectives = reviews, Impact = impact, Lessons = lessons },
            Acts = actions,
        });
    }

    public SnapshotMsg Open(OpenRequest request)
    {
        lock (gate)
        {
            if (!Ready.IsCompletedSuccessfully) throw new InvalidOperationException("Window replay is still in progress.");
            if (request.Place == "workspace") request = request with { Place = selected };
            if (shown?.Place != request.Place)
            {
                const string prefix = "session/";
                if (request.Place is "home" or "settings") transcript = null;
                else if (request.Place.StartsWith(prefix, StringComparison.Ordinal) && headers.ContainsKey(request.Place[prefix.Length..]))
                    transcript = Transcript(request.Place[prefix.Length..]);
                else throw new ArgumentException("Unknown place.", nameof(request));
            }
            var rows = Compose(request);
            sent = rows.ToDictionary(r => r.Id);
            rows.AddRange(recent.Select(id => headers[id].Row));
            dirty.Clear();
            shown = request;
            painted = position;
            if (changed.Task.IsCompleted) changed = new(TaskCreationOptions.RunContinuationsAsynchronously);
            return new(request.Place, ++seq, rows);
        }
    }

    /// <summary>After OPEN, stays ready until the next paint. Schedule a paint even if the signal
    /// arrived while the previous change was in transit.</summary>
    public Task Changed
    {
        get { lock (gate) return changed.Task; }
    }

    /// <summary>One CHANGE for the rows that differ since OPEN or the last paint. Folding continues
    /// at record speed. Only a paint or an open joins the current text fragments.</summary>
    public ChangeMsg? Paint()
    {
        lock (gate)
        {
            if (shown is null || !changed.Task.IsCompleted) return null;
            Dictionary<string, Row> next = [];
            List<Row> upsert = [.. dirty.Select(header => header.Row)];
            dirty.Clear();
            foreach (var row in Compose(shown))
            {
                // A row displaced by a fragment can re-enter the tail unchanged. Its new
                // appearance must outrank the removal, and keep that version until it changes.
                if (sent.TryGetValue(row.Id, out var prior) && row.Version <= prior.Version)
                    next.Add(row.Id, prior);
                else
                {
                    var update = prior is null && row.Version <= painted ? row with { Version = position } : row;
                    next.Add(row.Id, update);
                    upsert.Add(update);
                }
            }
            var remove = sent.Keys.Except(next.Keys).Select(id => new Gone(id, position)).ToList();
            sent = next;
            painted = position;
            changed = new(TaskCreationOptions.RunContinuationsAsynchronously);
            return upsert.Count == 0 && remove.Count == 0 ? null : new(++seq, [.. upsert.OrderBy(r => r.Version)], remove);
        }
    }

    List<Row> Compose(OpenRequest request)
    {
        Row Group(string id, string kind, IReadOnlyList<string> children, Words? title = null, Words? detail = null, string? grouping = null)
        {
            var prior = sent.GetValueOrDefault(id);
            if (prior is not null && prior.Detail == detail && prior.GroupBy == grouping && (prior.Children == children || prior.Children.SequenceEqual(children)) &&
                prior.Words.Args?.GetValueOrDefault("number") == title?.Args?.GetValueOrDefault("number")) return prior;
            return new(id, kind, position, title ?? new($"views.{kind}"), prior?.Since ?? at, at, new(0))
                { Children = children, Detail = detail, GroupBy = grouping };
        }

        var page = $"place/{request.Place}";
        order ??= [.. recent.Select(id => $"session/{id}")];
        List<Row> rows = [Group("place/shell", "shell", ["sessions", page]), Group("sessions", "list", order, grouping: groupBy)];
        if (panels.Count > 0)
        {
            var here = panels.Values.Where(p => p.Panel!.Place is null || p.Panel.Place == request.Place).ToArray();
            if (here.Length > 0)
            {
                rows.Add(Group("panels", "panels", [.. here.Select(p => p.Id)]));
                rows.AddRange(here);
            }
        }
        if (settings is not null) rows.Add(settings);
        if (accounts.Row is { } reading) rows.Add(reading);
        var children = new List<string>();
        if (request.Place == "home")
        {
            rows.AddRange(usage.Rows);
            rows.AddRange(map.Rows(request.Pages));
            if (tasks.Count > 0)
            {
                rows.Add(Group("board", "board", [.. board.Roots.Select(t => $"task/{t.Id}")], Words.Number("views.board", tasks.Count)));
                rows.AddRange(tasks.Values.Select(WithControls));
            }
        }
        else
            rows.AddRange(tasks.Values.Select(row => assignments.GetValueOrDefault(request.Place) == row.Id
                ? WithControls(row) : row with { Task = null, Children = [], Acts = [] }));
        if (request.Place == "settings")
        {
            if (settings is not null) children.Add(settings.Id);
            var count = Math.Max(1, request.Tail ?? 50);
            if (receipts.Count > count)
                rows.Add(Group($"{page}/earlier", "earlier", [], Words.Number("views.earlier", receipts.Count - count)));
            rows.AddRange(receipts.History.Take(count));
            rows.Add(Group(page, "page", children, new("views.settings")));
            return rows;
        }
        if (transcript is { } history)
        {
            var current = Header(request.Place)!.Current;
            rows.Add(Terminal(current.Id).Project(current));
            var tail = Math.Max(history.Through(request.Anchor), Math.Max(1, request.Tail ?? 50));
            if (history.Count > tail)
            {
                var earlier = Group($"{page}/earlier", "earlier", [], Words.Number("views.earlier", history.Count - tail));
                rows.Add(earlier);
                children.Add(earlier.Id);
            }
            foreach (var row in history.Tail(tail))
            {
                children.Add(row.Id);
                rows.Add(row);
            }
        }
        var home = request.Place == "home";
        rows.AddRange(receipts.Shown(request.Place));
        rows.Add(Group(page, "page", children, new(home ? "views.home" : "views.session"),
            (home ? order.Length : children.Count) == 0 ? new(home ? "empty" : "emptyTranscript") : null));
        return rows;
    }
}
