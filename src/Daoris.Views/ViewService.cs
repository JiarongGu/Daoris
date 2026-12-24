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
/// fresh service. A snapshot sees a whole commit, including both sessions when a helper starts.</summary>
public sealed class ViewService : IDisposable
{
    readonly Lock gate = new();
    readonly TaskCompletionSource<long> ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public delegate IEnumerable<(long Pos, Stored Message)> Broadcasts(string subject, string links, long through);
    readonly Broadcasts record;
    readonly Func<long, Stored?>? original;
    readonly Dictionary<string, SessionHeader> headers = [];
    readonly Dictionary<string, int> cards = [];
    readonly Dictionary<string, RoomWait> waiting = [];
    readonly HashSet<SessionHeader> dirty = [];
    string selected = "home", groupBy = "repository";
    Chat? transcript;
    // The conversations visited last stay folded, so returning to one reads nothing from the record. A chat of several keeps each of its sessions here.
    const int Visited = 4;
    readonly List<(string Session, SessionRows Rows)> visited = [];
    readonly PermissionReceipts receipts = new();
    readonly OpenCards held = new();
    readonly Board board = new();
    // Search can replay a transcript outside the watch lock. Keep the answer at the time of the offer, even after a correction.
    readonly System.Collections.Concurrent.ConcurrentDictionary<string, ReturnedPart> replies = new();
    readonly Requests requests;
    readonly Exchanges exchanges;
    readonly MapRows map = new();
    ImmutableDictionary<string, Row> tasks = ImmutableDictionary<string, Row>.Empty;
    readonly Dictionary<string, TaskCompletionSource> openings = [];
    readonly Dictionary<string, IReadOnlyList<string>> retrospectives = [];
    Row? settings;
    string? revision;
    readonly HashSet<string> switchWarnings = [];
    string? starterNote;
    OpenRequest? shown;
    readonly Picture picture = new();
    TaskCompletionSource changed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    TaskCompletionSource watched = new(TaskCreationOptions.RunContinuationsAsynchronously);
    Row? machine;
    long position;
    DateTimeOffset at;

    readonly AccountRows accounts;
    readonly ExtensionRows extensions = new();
    readonly TurnUsage usage = new();
    readonly Displays panels;
    readonly Dictionary<string, TerminalRow> terminals = [];
    readonly TimeProvider time;
    bool closed;

    /// <summary>How long a working session waiting on nothing stays silent before its row says so.</summary>
    public static readonly TimeSpan QuietAfter = TimeSpan.FromMinutes(10);
    /// <summary>The same while a program or a door it called is still at work.</summary>
    public static readonly TimeSpan QuietAtWork = TimeSpan.FromHours(1);
    // One timer for the next visible change without a record write. A restart uses the
    // recorded progress times, and neither silence nor an account reset stops a session.
    ITimer? timer;
    DateTimeOffset? due;

    /// <summary><paramref name="original"/> reads one message by its place in the record. Showing a conversation opened from another one needs it.</summary>
    public ViewService(Broadcasts record, TimeProvider? clock = null, IEnumerable<DisplaySource>? displays = null, Func<long, Stored?>? original = null)
    {
        this.original = original;
        time = clock ?? TimeProvider.System;
        accounts = new(time, Schedule);
        requests = new(board, headers, held, header => Stir(header));
        exchanges = new(headers);
        this.record = record;
        panels = new(displays ?? [], time, Drawn);
        Watch = new([.. panels.Kinds, .. SessionFact.Watched, .. PermissionReceipts.Watched, .. Board.Watched.Except(SessionFact.Watched), .. Map.RepositoryMap.Watched, .. ExtensionRows.Watched,
            ConfigurationService.Rejected, WindowAsks.Navigation], Apply, CaughtUp);
    }

    // A contribution draws on its own worker, long after the record that moved it was applied here.
    void Drawn(IReadOnlyList<Panel> panels)
    {
        lock (gate)
            if (!closed && shown is { } open && panels.Any(p => p.ShowsAt(open.Place))) Signal();
    }

    // The next paint reads whatever is there by then. Only a change this place shows may wake it.
    void Signal()
    {
        if (shown is not null) changed.TrySetResult();
    }

    // A session's row moved. In a chat of several the chat's own row tells of it too.
    void Stir(SessionHeader header, long? news = null)
    {
        dirty.Add(header);
        if (Chat(header) is not { } chat || chat == header) return;
        chat.Stir(news);
        dirty.Add(chat);
    }

    /// <summary>The session a person finds this one's lines under: the one its chat began with, or itself.</summary>
    SessionHeader Chat(SessionHeader header) => header.Start.Circle is { } circle && headers.TryGetValue(circle, out var chat) ? chat : header;

    SessionHeader? Header(string row) => row.StartsWith("session/", StringComparison.Ordinal) ? headers.GetValueOrDefault(row[8..]) : null;
    static string? TaskOf(string row) => row.StartsWith("task/", StringComparison.Ordinal) ? row[5..] : null;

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
            Stir(header);
            Signal();
        }
    }

    public Message? Navigation(PressRequest press, bool retry = false)
    {
        lock (gate) return NavigationEdit.From(press, Known(press.Row),
            Header(press.Row)?.Navigation ?? (TaskOf(press.Row) is { } task ? requests.Navigation(task) : null), retry);
    }

    bool Known(string row) => Header(row) is not null || tasks.ContainsKey(row);

    // Query the same projection used by Open and Paint without changing the
    // watched place. Work rechecks the tree at commit if a change races us.
    public string? Unavailable(PressRequest press)
    {
        const string stale = "views.stale";
        var (id, version, verb, _, _) = press;
        lock (gate)
        {
            // The agent can take a message up between the paint and the press. The page says so and keeps the words.
            if (SessionActs.OnQueue(verb) && id.StartsWith("session/", StringComparison.Ordinal))
                return Header(id)?.Row.Queue?.FirstOrDefault(m => m.Number == press.Number("entry"))?.Acts.Contains(verb) == true ? null : "views.queueTaken";
            // Words for some of a chat go to them, whatever became of the one it began with. Whoever only joins now has no row to ask yet.
            if (verb == "send" && press.Value(RuntimeProtocol.ToAttr) is { ValueKind: JsonValueKind.Array } to && Header(id) is { } chat)
                return to.EnumerateArray().All(seat => seat.GetString() is { } name && chat.Members.Contains(name.StartsWith("session/", StringComparison.Ordinal) ? name[8..] : name)
                    && headers[name.StartsWith("session/", StringComparison.Ordinal) ? name[8..] : name].Acts.Contains(verb)) ? null : stale;
            if ((SessionActs.Kind(verb) is not null || verb == "split") && id.StartsWith("session/", StringComparison.Ordinal))
                return Header(id)?.Acts.Contains(verb) == true ? null : stale;
            // Any conversation can be opened from, whatever became of it.
            if (verb == "branch") return Header(id) is null ? stale : null;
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
                // Its files are only read.
                if (verb == "inspect") return null;
                if ((verb is "land" or "accept" or "abandon" || Board.Steering.Contains(verb)) && version != task.Revision)
                    return "tasks.changed";
                row = WithControls(row);
                if (!row.Acts.Contains(verb)) return stale;
                if (row.Task!.Steering.FirstOrDefault(s => s.Action == verb) is { } offer)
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
                var row = (shown?.Place == "home" ? map.Rows(shown.Pages, details: true) : map.Unshown()).FirstOrDefault(r => r.Id == id);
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
        // A file that was given is read where Daoris keeps it. The copy an agent works beside can be changed, and goes with its folder.
        var opens = read.Mode is "file" or "preview" or "save";
        if (opens && read.Path.StartsWith(KeptFile.Placed + "/", StringComparison.Ordinal) && read.Path[(KeptFile.Placed.Length + 1)..] is var kept && KeptFile.Names(kept))
        {
            var folder = new KeptFile("", kept, 0).Folder;
            return home is null ? new(PressReply.Denied("inspect.missing"))
                : new(Browse: new($"{home}/{folder}", null, null, null, read with { Path = kept[(folder.Length + 1)..] }));
        }
        // What a task's result holds is read there too, whatever became of the room it was made in.
        if (row.StartsWith("task/", StringComparison.Ordinal))
        {
            if (!opens) return new(PressReply.Denied("views.invalid"));
            lock (gate)
                return home is not null && tasks.ContainsKey(row) && board[row[5..]].Latest?.Files is [var first, ..]
                    ? new(Browse: new($"{home}/{first.Folder}", null, null, null, read)) : new(PressReply.Denied("inspect.missing"));
        }
        if (read.Mode == "find")
        {
            (Row, Act?)[] lines;
            lock (gate)
            {
                if (shown?.Place != row || transcript is null) return null;
                lines = transcript.Everything();
            }
            return new(new PressReply(Found: Found.Of(lines, read.Path)));
        }
        lock (gate)
        {
            if (shown?.Place != row || transcript is null || Header(row)?.Row.Evidence.Request is not { } source) return null;
            if (read.Mode == "act") return new(transcript.Detail(read.Path) is { } act ? new(Act: act) : PressReply.Denied("inspect.missing"));
            var made = transcript.Outputs;
            if (read.Mode == "index") return new(PaneView.Index(made, read));
            if (read.Mode == "materials")
                return new(new PressReply(Index: new([], [], [], null, $"materials/{made.Max(m => m.Outputs.Version)}") { Materials = transcript.Materials() }));
            if (read.Mode == "artifact")
                return PaneView.Artifact(long.TryParse(read.Path, out var seq) ? made.Select(m => m.Outputs.Result(seq)).FirstOrDefault(a => a is not null) : null, read, home);
            if (read.Mode is not ("plan" or "file" or "changes" or "committed" or "preview" or "save"))
                return new(PressReply.Denied("views.invalid"));
            var root = source;
            while (root.Parent is { } parent && headers[parent.Session].Row.Evidence.Request is { } start) root = start;
            assigned = headers[root.Session].Task is { } task ? tasks[$"task/{task}"] : null;
            if (read.Mode != "plan")
                return new(Browse: new(source.Folder, root.Checkout, root.FolderIdentity, assigned?.Task?.Branch, read),
                    Observed: made.Max(m => m.Outputs.ReadAt(read.Path, observation)));
            // Each has a plan of their own. The place shows the one that moved last.
            var outputs = made.MaxBy(m => m.Outputs.PlanVersion).Outputs;
            // Take the current rows by reference. Only a plan walks them, outside the watch.
            (snapshot, steps, version) = (tasks, outputs.Steps, outputs.PlanVersion);
        }
        return new(PaneView.Plan(snapshot, assigned, steps, version, read.Stamp));
    }

    Chat Transcript(SessionHeader header)
    {
        var chat = new Chat(header.Id);
        foreach (var id in header.Members)
        {
            var at = visited.FindIndex(v => v.Session == id);
            var rows = at < 0 ? new SessionRows(headers[id].Start.Role, replies) : visited[at].Rows;
            if (at >= 0) visited.RemoveAt(at);
            else Replay(rows, id, position, Whole);
            visited.Add((id, rows));
            chat.Add(id, rows, headers[id].Since);
        }
        visited.RemoveRange(0, Math.Max(0, visited.Count - Math.Max(Visited, header.Members.Count)));
        if (shown?.Place != $"session/{header.Id}") chat.Visit(header.Navigation);
        else chat.Unread = transcript?.Unread;
        return chat;
    }

    // A conversation opened from another one names its first lines by where the record holds them. They are read only for whoever shows it.
    SessionFact Whole(SessionFact fact) => fact is SessionFact.Branched branch ? branch.Whole(seq => original!(seq)!.Message) : fact;

    // A search finds a line in the conversation it was said in, so where it was taken along its place is enough.
    static SessionFact Placed(SessionFact fact) => fact is SessionFact.Branched branch ? branch.With(line => new(line.N, Entry.Said, "")) : fact;

    // The record serialises its own readers, so a search can fold a conversation here without holding up the watch.
    int Replay(SessionRows rows, string id, long through, Func<SessionFact, SessionFact> lines)
    {
        var facts = 0;
        foreach (var (pos, stored) in record(id, RuntimeProtocol.Requested, through))
        {
            if (!SessionFact.Watched.Contains(stored.Message.Kind)) continue;
            var fact = SessionFact.Read(stored.Message);
            if (fact.Session != id && !(fact is SessionFact.Requested start && start.Parent?.Session == id)) continue;
            rows.Apply(new(lines(fact), pos, stored.Seq, stored.Message.Re, stored.At));
            facts++;
        }
        return facts;
    }

    /// <summary>One page of a search through every task and conversation, open or not. The first page holds the tasks, whose stories are
    /// already folded, and each page then reads conversations from the newest to the oldest. A conversation keeps the position it began at,
    /// so work that moves on between two pages neither hides one nor shows it twice. Nothing is indexed or kept afterwards.</summary>
    public Recalled Recall(string words, string? project = null, long? before = null)
    {
        var terms = words.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (terms.Length == 0) return new([], 0, null);
        (string Place, Row[] Lines)[] stories;
        (string Id, (string Id, string Role, long Since)[] Members, long Since, bool Assigned)[] sessions;
        long through;
        lock (gate)
        {
            // A conversation on a task belongs where the task does, even when it ran in a folder of its own.
            bool Within(Row row) => project is null || (row.Groups?.Repository ?? row.Groups?.Workspace) == project;
            Row Owner(SessionHeader header) => header.Task is { } task && tasks.TryGetValue($"task/{task}", out var row) ? row : header.Row;
            stories = before is not null ? [] : [.. tasks.Values.Where(Within).OrderByDescending(t => t.Since)
                .Select(t => (t.Id, requests.Story(t.Id["task/".Length..]).Told.ToArray()))];
            sessions = [.. headers.Values.Where(h => (before is null || h.Since < before) && Chat(h) == h && Within(Owner(h))).OrderByDescending(h => h.Since)
                .Select(h => (h.Id, h.Members.Select(m => (m, headers[m].Start.Role, headers[m].Since)).ToArray(), h.Since, h.Task is not null))];
            through = position;
        }
        List<FoundIn> places = [.. stories.Select(s => FoundIn.Of(s.Place, s.Lines.Select(line => (line, (Act?)null)), terms)).OfType<FoundIn>()];
        var (read, facts, most) = (0, 0, places.Count + Recalled.Page);
        foreach (var (id, members, _, assigned) in sessions)
        {
            if (places.Count >= most || facts >= Recalled.Facts) break;
            Chat Whole(Func<(string Id, string Role, long Since), SessionRows> folded)
            {
                var chat = new Chat(id);
                foreach (var member in members) chat.Add(member.Id, folded(member), member.Since);
                return chat;
            }
            (Row Line, Act? Act)[]? lines = null;
            lock (gate)
                if (members.All(m => visited.Exists(v => v.Session == m.Id))) lines = Whole(m => visited.Find(v => v.Session == m.Id).Rows).Everything();
            lines ??= Whole(m =>
            {
                var rows = new SessionRows(m.Role, replies);
                facts += Replay(rows, m.Id, through, Placed);
                return rows;
            }).Everything();
            if (FoundIn.Of($"session/{id}", lines.Where(l => l.Line.Source is null && FoundIn.Said(l.Line, assigned)), terms) is { } found) places.Add(found);
            read++;
        }
        return new(places, sessions.Length - read, read < sessions.Length ? sessions[read - 1].Since : null);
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
        panels.Dispose();
    }

    public void Accounts(IReadOnlyList<ProviderReading> readings)
    {
        lock (gate)
        {
            accounts.Update(readings);
            Signal();
        }
    }

    /// <summary>Completed while the place shows something no fact records, so somebody has to look: how loaded the machine is, on Home, or who
    /// stands on the bus, in Settings.</summary>
    public Task LiveShown
    {
        get { lock (gate) return watched.Task; }
    }

    public bool ShowsMachine { get { lock (gate) return shown?.Machine == true; } }
    public bool ShowsServices { get { lock (gate) return shown?.Place == "settings"; } }

    /// <summary>What the services do on the bus now, by the kernel's word, or null where it could not be read. What each driver has at work is
    /// already folded here.</summary>
    public void Services(IReadOnlyList<ServiceStanding>? standing)
    {
        lock (gate)
            if (shown?.Place == "settings" && extensions.Look(standing, headers.Values.Select(h => h.Driving).OfType<string>().CountBy(p => p).ToDictionary()))
                Signal();
    }

    public void Machine(MachineView? reading, Words? problem = null, string? why = null)
    {
        lock (gate)
        {
            if (shown?.Machine != true) return;
            var now = time.GetUtcNow();
            machine = new("machine", "machine", (machine?.Version ?? 0) + 1, new("machine.title"), machine?.Since ?? now, now, new(0))
                { Machine = reading, Detail = problem, Text = why };
            Signal();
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
            Stir(header);
            Signal();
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
                Stir(header);
                refresh = true;
            }
            Schedule(header.QuietDue);
        }
        if (refresh) Signal();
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
            panels.Apply(read);
            if (read.Message.Message is { Kind: WindowAsks.Navigation } navigation)
            {
                var edit = JsonSerializer.Deserialize<NavigationEdit>(navigation.Body, Messages.Json)!;
                if (edit.Verb == "select") selected = navigation.Subject;
                else if (edit.Verb == "groupBy") groupBy = edit.Text!;
                else if (edit.Visit is { } visit && tasks.TryGetValue(navigation.Subject, out var row))
                {
                    var task = row.Task!;
                    PutTask(row with { Version = NextVersion(row.Id),
                        Task = task with { Bookmark = HistoryBookmark.Apply(task.Bookmark, edit.Position, visit) } });
                }
                else if (Header(navigation.Subject) is { } header)
                {
                    header.Edit(edit, position);
                    dirty.Add(header);
                }
                else if (TaskOf(navigation.Subject) is { } entry) requests.Edit(entry, edit, position);
                Signal();
                return;
            }
            var message = read.Message.Message;
            if (ExtensionRows.Watched.Contains(message.Kind))
            {
                extensions.Apply(read);
                if (shown?.Place == "settings") Signal();
                return;
            }
            if (message.Kind is ConfigurationService.Loaded or ConfigurationService.Changed or ConfigurationService.Rejected)
            {
                // Startup repeats the listing. Preserve the original evidence
                // for an unchanged revision just as Map does for registrations.
                var body = message.Kind == ConfigurationService.Rejected ? default : JsonElement.Parse(message.Body);
                if (extensions.Settings(read, body, message.Kind == ConfigurationService.Loaded) && shown?.Place == "settings") Signal();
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
                        new(read.Message.Seq, message.Re)) { Acts = ["read", "write", "start"], Text = switchWarnings.Count == 0 && starterNote is null ? message.Text : string.Join("\n", warnings) };
                    Signal();
                }
                if (message.Kind == ConfigurationService.Rejected) return;
            }
            if (Map.RepositoryMap.Watched.Contains(message.Kind))
            {
                if (map.Apply(read) && (shown?.Place == "home" || message.Kind is ConfigurationService.Loaded or ConfigurationService.Changed))
                    Signal();
                return;
            }
            if (Board.Watched.Contains(message.Kind) && !SessionFact.Watched.Contains(message.Kind))
            {
                var (prior, task) = board.Take(read.Message);
                if (message.Kind == RuntimeProtocol.Learned)
                {
                    lessonRows.Clear();
                    // A lesson changes no task. One from a conversation of its own has none, and every task of its place still shows it.
                    if (task is not null) requests.Observe(read.Message, task, task, position);
                }
                else if (Board.OwedFacts.Contains(message.Kind))
                {
                    if (Board.ConversationReply(read.Message, task!) is { } operation)
                        replies[operation] = new(task!.Id, task.Status == "done" && task.Draft is { } result ? result.Text : task.Title, Grouping.Of(task), ReturnedResult.Of(task));
                    // A call that keeps failing, or is answered at last, moves where a task stands without a change of the task itself.
                    if (task == prior) return;
                }
                else
                {
                    ApplyTask(read.Message, task!);
                    requests.Observe(read.Message, prior, task!, position);
                }
                Signal();
                return;
            }
            if (PermissionReceipts.Watched.Contains(read.Message.Message.Kind))
            {
                held.Fold(read.Message);
                var receipt = receipts.Fold(read);
                if (receipt is not null) requests.Decided(receipt.Card.Session, receipt.Card.Seq);
                if (receipt is not null || message.Kind == ConfigurationService.Ask && requests.Count > 0) Signal();
                return;
            }
            if (!SessionFact.Watched.Contains(message.Kind)) return;
            var fact = SessionFact.Read(read.Message.Message);
            var (listed, reading) = (tasks, accounts.Row);
            var worked = board.Take(read.Message, fact).Task;
            var acted = Board.Doings.Contains(message.Kind) ? worked : null;
            // Words and files changed in one conversation can have gone on to other tasks, which go by what stands now.
            if (fact is SessionFact.Revised or SessionFact.Unsaid) foreach (var reached in board.Touched.ToArray()) ApplyTask(read.Message, reached);
            else if (worked is not null && acted is null)
            {
                if (fact is SessionFact.Entered) ApplyTask(read.Message, worked);
                else if (fact is SessionFact.TurnStarted or SessionFact.Taken)
                    headers[fact.Session].WaitForTasks(board.WaitingOnTeam(worked));
                else RefreshControls(worked);
            }
            var observation = new Observation(fact, position, read.Message.Seq, read.Message.Message.Re, at);
            void Update(string id)
            {
                if (!headers.TryGetValue(id, out var header))
                {
                    headers[id] = header = new((SessionFact.Requested)fact, read.Message.At, position, waiting);
                    if (cards.ContainsKey(id)) header.Cover(true);
                    requests.Start(header);
                    // Someone who joins a chat that is folded here is folded with it from their first fact.
                    if (Chat(header) is var chat && chat != header && visited.Exists(v => v.Session == chat.Id))
                    {
                        visited.Add((id, new(header.Start.Role, replies)));
                        if (transcript?.Id == chat.Id) transcript = Transcript(chat);
                    }
                }
                if (header.Observe(observation) | header.Tick(time.GetUtcNow())) Stir(header, header.Navigation.Completed == observation.Pos ? observation.Pos : null);
                Schedule(header.QuietDue);
                if (visited.Find(v => v.Session == id).Rows is { } rows) rows.Apply(observation with { Fact = Whole(fact) });
            }
            var before = fact is SessionFact.TurnEnded ? headers.GetValueOrDefault(fact.Session)?.Current : null;
            Update(fact.Session);
            requests.Observe(observation, headers[fact.Session]);
            if (acted is not null) requests.Acted(acted, observation);
            if (fact is SessionFact.RunOpened run && run.Sent.Any(span => span.First == 1))
                Received(fact.Session, headers[fact.Session].Current.Lessons);
            if (fact is SessionFact.Entered { Entry: { Lessons: { } told } words }) bringing[(fact.Session, words.N)] = told;
            // The part can have been sent on again by the time the words that tell of its result arrive.
            if (fact is SessionFact.Entered { Entry: { From: Daoris.Work.WorkProtocol.Author, OperationId: { } call } line } && replies.TryGetValue(call, out var reply)
                && board[reply.Task] is { Settled: true } part && ReturnedResult.Of(part) == reply.Result) requests.Returned(part.Id, $"session/{fact.Session}/entry/{line.N}");
            if (((fact as SessionFact.TurnStarted)?.Input ?? (fact as SessionFact.Taken)?.Entry) is { } taken)
                if (bringing.Remove((fact.Session, taken), out var brought)) Received(fact.Session, brought);
            if (fact is SessionFact.Used or SessionFact.TurnEnded)
                usage.Apply(headers[fact.Session].Current, observation);
            if (fact is SessionFact.AccountUsed or SessionFact.TurnEnded)
                accounts.Apply(before, headers[fact.Session].Current, fact, read.Message.Seq, at);
            if (fact is SessionFact.Requested { Parent: { } parent }) Update(parent.Session);
            if (fact is SessionFact.Requested { Origin: { } origin } && headers.TryGetValue(origin.Session, out var first))
            {
                first.Branch(fact.Session, origin);
                dirty.Add(first);
            }
            // Most facts are text and readings from sessions this place does not show.
            if (exchanges.Observe(observation) | dirty.Count > 0 || shown?.Place == $"session/{Chat(headers[fact.Session]).Id}" || (TaskOf(shown?.Place ?? "") is not null && headers[fact.Session].Task is not null) ||
                listed != tasks || !ReferenceEquals(reading, accounts.Row)) Signal();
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
        PutTask(new(id, "task", position, new("views.request"), prior?.Since ?? at, at, new(fact.Seq, fact.Message.Re))
        {
            Children = prior?.Children ?? [],
            Text = task.Title,
            Groups = Grouping.Of(task),
            Answers = task.Answers,
            // The person can hand work out of a conversation themselves, and the conversation shows who did.
            Voice = task is { Conversation: not null, From: RuntimeProtocol.Person } ? Voice.Person : null,
            Task = BoardTask.Of(task) with { Bookmark = prior?.Task?.Bookmark, Blockers = Blockers(task) },
        });
        RefreshControls(task);
        if (openings.Remove(id, out var opening)) opening.TrySetResult();
    }

    // Capacity or a longer tail can change a row without a record write. Its paint must outrank the
    // last one, while the revision sent back to Work stays on the record.
    long NextVersion(string id) => Math.Max(position, (picture[id]?.Version ?? 0) + 1);

    // A change is felt beyond its own task: by every lead above it and by whoever waited for it.
    void RefreshControls(BoardItem task)
    {
        foreach (var item in board.Touched)
        {
            var row = tasks[$"task/{item.Id}"];
            PutTask(row with
            {
                Children = [.. item.Children.Select(child => $"task/{child}")],
                State = new($"views.task.{item.DisplayState}"),
                Version = NextVersion(row.Id), At = at,
                Task = row.Task! with { Revision = item.Version },
            });
            // What came back and the words that tell of it share a commit. Keep the wait until the writer takes them up, but not for a part it let go.
            var waits = board.WaitingOnTeam(item);
            if ((waits || task.Dropped) && item.Holder is { } holder && headers.TryGetValue(holder, out var header) && header.WaitForTasks(waits))
                dirty.Add(header);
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
    readonly Dictionary<(string? Workspace, string Repository, string? Role, string? Companion), BoardLesson[]> lessonRows = [];

    // Guidance that changed under a conversation, by the words it goes with, until a turn takes them.
    readonly Dictionary<(string Session, int Entry), IReadOnlyList<Lesson>> bringing = [];

    // A preparation can sit in the queue and never reach a driver. Entry 1 is the pin.
    void Received(string session, IReadOnlyList<Lesson> lessons)
    {
        var id = $"session/{session}";
        foreach (var lesson in lessons)
        {
            var sent = recipients.GetValueOrDefault(lesson.Id) ?? [];
            if (sent.Contains(id)) continue;
            recipients[lesson.Id] = [.. sent, id];
            lessonRows.Clear();
        }
    }

    IReadOnlyList<BoardLesson> Lessons((string? Workspace, string Repository, string? Role, string? Companion) at)
    {
        if (board.Lessons.Count == 0) return [];
        if (!lessonRows.TryGetValue(at, out var result))
            lessonRows[at] = result = BoardLesson.For(at, board.Guidance, recipients);
        return result;
    }

    /// <summary>What was learned for whoever works in a session, with all its versions. A reader has no role's or companion's own practice.</summary>
    public IReadOnlyList<BoardLesson> Learned(string session)
    {
        lock (gate)
        {
            if (!headers.TryGetValue(session, out var header)) return [];
            var (place, role, companion, reads) = (header.Start.Place, header.Start.Role, header.Start.Companion, header.Start.ReadOnly);
            return Lessons((place.Workspace, place.Repository ?? "", reads ? null : role, reads ? null : companion));
        }
    }

    // An agent's state or a live card moves a request without any change of the task itself.
    Row Stand(Row row)
    {
        var item = board[row.Id[5..]];
        var stand = requests.Stand(item);
        var (navigation, talk, sessions, told) = (requests.Navigation(item.Id), requests.Talk(item), requests.Sessions(item), requests.HandedAt(item));
        if (row.Sessions is { } known && known.SequenceEqual(sessions) && row.Navigation == navigation && row.Task!.Talk == talk && row.HandedAt == told &&
            row.Section == stand.Section && row.Signal == stand.Signal && row.Until == stand.Until && row.Quiet == stand.Quiet && row.RetryAt == stand.RetryAt &&
            stand.Words.Same(row.Detail)) return row;
        return PutTask(row with
        {
            Version = NextVersion(row.Id), Detail = stand.Words, Section = stand.Section, Signal = stand.Signal, Until = stand.Until,
            Quiet = stand.Quiet, RetryAt = stand.RetryAt, Sessions = sessions, Navigation = navigation, HandedAt = told, Task = row.Task! with { Talk = talk },
        });
    }

    Row WithControls(Row row)
    {
        var item = board[row.Id[5..]];
        var blockers = Blockers(item);
        var targets = board.Targets(item);
        // What a part can still be told follows its lead's state too.
        Steer[] steering = [.. board.Choices(item)];
        var task = row.Task!;
        var reviews = retrospectives.GetValueOrDefault(item.Id) ?? task.Retrospectives;
        var proposal = item.Retrospective is null ? null : tasks.GetValueOrDefault($"task/{Team.ProposalId(item)}")?.Id;
        var impact = map.Impact(item, task.Impact);
        string[] actions = [.. board.Actions(item), "learn", .. steering.Select(s => s.Action)];
        var lessons = Lessons((item.Workspace, item.Repository, item.Role, item.Companion));
        if (task.Retrospectives == reviews && task.Proposal == proposal && impact == task.Impact && row.Acts.SequenceEqual(actions) &&
            task.Blockers.SequenceEqual(blockers) && task.Targets.SequenceEqual(targets) && task.Steering.SequenceEqual(steering) &&
            BoardLesson.Same(lessons, task.Lessons)) return row;
        return PutTask(row with
        {
            Version = NextVersion(row.Id), Task = task with
                { Blockers = blockers, Targets = targets, Steering = steering, Proposal = proposal, Retrospectives = reviews, Impact = impact, Lessons = lessons },
            Acts = actions,
        });
    }

    /// <summary>Shows a place. A page that names the step it holds gets the rows after it, any other page the whole place.</summary>
    public SnapshotMsg Open(OpenRequest request, long? held = null)
    {
        lock (gate)
        {
            if (!Ready.IsCompletedSuccessfully) throw new InvalidOperationException("Window replay is still in progress.");
            if (request.Place == "workspace") request = request with { Place = selected };
            if (request.Place is not ("home" or "settings") && !Known(request.Place)) throw new ArgumentException("Unknown place.", nameof(request));
            // One who was asked into a chat has no place of their own: what they said is there.
            if (Header(request.Place) is { } joined && Chat(joined) is var chat && chat != joined) request = request with { Place = $"session/{chat.Id}" };
            transcript = Header(request.Place) is { } session ? Transcript(session) : null;
            if (request.Machine != true) machine = null;
            if (request.Place != "settings") extensions.Look(null, new Dictionary<string, int>());
            if (request.Machine == true || request.Place == "settings") watched.TrySetResult();
            else if (watched.Task.IsCompleted) watched = new(TaskCreationOptions.RunContinuationsAsynchronously);
            shown = request;
            panels.Open();
            var rows = Compose(request);
            picture.Advance(rows, dirty.Select(header => header.Row));
            dirty.Clear();
            if (changed.Task.IsCompleted) changed = new(TaskCreationOptions.RunContinuationsAsynchronously);
            return picture.Open(request.Place, rows.Select(r => r.Id).Concat(headers.Keys.Select(id => $"session/{id}")), held);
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
            changed = new(TaskCreationOptions.RunContinuationsAsynchronously);
            var change = picture.Advance(Compose(shown), dirty.Select(header => header.Row));
            dirty.Clear();
            return change;
        }
    }

    List<Row> Compose(OpenRequest request)
    {
        Row Group(string id, string kind, IReadOnlyList<string> children, Words? title = null, Words? detail = null, string? grouping = null, string? text = null)
        {
            var prior = picture[id];
            if (prior is not null && prior.Detail == detail && prior.GroupBy == grouping && prior.Text == text && (prior.Children == children || prior.Children.SequenceEqual(children)) &&
                prior.Words.Args?.GetValueOrDefault("number") == title?.Args?.GetValueOrDefault("number")) return prior;
            return new(id, kind, NextVersion(id), title ?? new($"views.{kind}"), prior?.Since ?? at, at, new(0))
                { Children = children, Detail = detail, GroupBy = grouping, Text = text };
        }

        var page = $"place/{request.Place}";
        List<Row> rows = [Group("place/shell", "shell", ["sessions", page]), Group("sessions", "list", requests.Order, grouping: groupBy),
            Group("attention", "attention", requests.Attention)];
        if (panels.At(request.Place) is { Count: > 0 } here)
        {
            rows.Add(Group("panels", "panels", [.. here.Select(p => p.Id)]));
            rows.AddRange(here);
        }
        if (settings is not null) rows.Add(settings);
        if (accounts.Row is { } reading) rows.Add(reading);
        if (accounts.SignIn) rows.Add(Group("notice/signIn", "notice", [], new("views.signIn")));
        var children = new List<string>();
        if (request.Place == "home")
        {
            if (machine is not null) rows.Add(machine);
            rows.AddRange(usage.Rows);
        }
        rows.AddRange(map.Rows(request.Pages, request.Place == "home"));
        // Home and the open request need what can be done with a task. The list beside another place needs a title, a mark and a sentence.
        // So does a conversation with what it handed out.
        var whole = TaskOf(request.Place) is { } root ? requests.Tree(root).ToHashSet() : Header(request.Place) is not { } talk ? []
            : talk.Task is { } assigned ? [$"task/{assigned}"] : requests.HandedOut(talk).ToHashSet();
        foreach (var header in headers.Values)
            if (requests.Follow(header)) Stir(header);
        rows.AddRange(tasks.Values.Select(Stand).Select(row => request.Place == "home" || whole.Contains(row.Id)
            ? WithControls(row)
            : picture[row.Id] is { } held && held.Version >= row.Version ? held : row with { Task = null, Children = [], Acts = [] }));
        // What went from one agent to another here, however far it went on, and what came in from elsewhere.
        IReadOnlyList<string> working = [.. (tasks.GetValueOrDefault(request.Place)?.Sessions ?? Header(request.Place)?.Row.Sessions ?? []).Select(row => row["session/".Length..])];
        var seated = Header(request.Place)?.Members ?? [];
        if (exchanges.Around([.. seated, .. working], seated, id => picture[id], NextVersion) is { Count: > 0 } turned)
        {
            rows.Add(Group("exchanges", "exchanges", [.. turned.Select(t => t.Id)]));
            rows.AddRange(turned);
        }
        if (request.Place == "settings")
        {
            if (settings is not null) children.Add(settings.Id);
            rows.AddRange(extensions.Rows);
            var count = Math.Max(1, request.Tail ?? 50);
            if (receipts.Count > count)
                rows.Add(Group($"{page}/earlier", "earlier", [], Words.Number("views.earlier", receipts.Count - count)));
            rows.AddRange(receipts.History.Take(count));
            rows.Add(Group(page, "page", children, new("views.settings")));
            return rows;
        }
        // A line of a request's story stands for many entries of a conversation.
        var tail = Math.Max(1, request.Tail ?? (TaskOf(request.Place) is null ? 50 : 20));
        void Mark(Row row)
        {
            rows.Add(row);
            children.Add(row.Id);
        }
        if (TaskOf(request.Place) is { } open)
        {
            var story = requests.Story(open);
            tail = Math.Max(tail, story.Reach(request.Anchor));
            if (story.Count > tail) Mark(Group($"{page}/earlier", "earlier", [], Words.Number("views.earlier", story.Count - tail)));
            foreach (var line in story.Tail(tail, receipts.For)) Mark(line);
            rows.Add(Group(page, "page", children, new("views.request")));
            return rows;
        }
        if (transcript is { } history)
        {
            var current = Header(request.Place)!.Current;
            rows.Add(Terminal(current.Id).Project(current));
            var read = history.Read(tail, request.Anchor);
            if (read.Earlier > 0) Mark(Group($"{page}/earlier", "earlier", [], Words.Number("views.earlier", read.Earlier), text: read.Asked));
            foreach (var (row, line) in read.Rows)
            {
                if (row.Id == history.Unread) Mark(Group($"{page}/new", "new", []));
                if (line) children.Add(row.Id);
                rows.Add(row);
            }
        }
        var home = request.Place == "home";
        // What anyone in a chat was allowed stands where they asked it, whichever of its sessions that was.
        rows.AddRange(Header(request.Place) is { } asked ? asked.Members.SelectMany(member => receipts.Shown($"session/{member}")) : receipts.Shown(request.Place));
        var place = Group(page, "page", children, new(home ? "views.home" : "views.session"),
            (home ? requests.Order.Count : children.Count) == 0 ? new(home ? "home.hint" : "emptyTranscript") : null);
        if (transcript?.Outputs.Max(m => m.Outputs.Version) is { } made && place.Outputs != made)
            place = place with { Version = NextVersion(page), At = at, Outputs = made };
        if (transcript?.Relays is { Count: > 0 } relays && !relays.SequenceEqual(place.Relays ?? []))
            place = place with { Version = NextVersion(page), At = at, Relays = relays };
        rows.Add(place);
        return rows;
    }
}
