using System.Text.Json;
using Daoris.Configuration;
using Daoris.Copies;
using Daoris.Delivery;
using Daoris.Hal.Protocol;
using Daoris.Kernel;
using Daoris.Map;
using Daoris.Runtime;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Work;

public sealed partial class WorkService
{
    readonly RecordWrites writes;
    readonly Board board = new();
    readonly RepositoryMap map = new();
    Handle Handle => writes.Handle;
    static JsonSerializerOptions Wire => JsonSerializerOptions.Web;
    readonly StringComparer folders;
    WorkService(RecordWrites writes, StringComparer folders) => (this.writes, this.folders) = (writes, folders);

    // Every role is given status by default, so its declaration is Configuration's built-in.
    public static IReadOnlyDictionary<string, Door> Doors => field ??=
        SettingsFile.ReadDoors(typeof(WorkService), new(Member)).Add("status", Profile.BuiltInDoors["status"]);

    public static async Task<WorkService> OpenAsync(Handle handle, TimeSpan lease, TimeProvider clock, CancellationToken until, StringComparer? folders = null)
    {
        var service = new WorkService(new(handle, clock, lease, TimeSpan.FromMilliseconds(100)), folders ?? StringComparer.Ordinal);
        const string watch = "work.facts";
        service.historyThrough = await service.writes.RetryAsync(() => handle.DeclareAndJoinAsync(watch,
            [.. Board.Watched, .. DispatchFacts, .. ReaderFacts, .. RepositoryMap.Watched, CopiesService.Take, Start,
                // The attempt a writer opened at carries its role's reviseOnce.
                Runtime.Protocol.RuntimeProtocol.Opened,
                // What the person says in a writer's session goes on the task it holds (Board.Observe).
                Runtime.Protocol.RuntimeProtocol.Entered, Runtime.Protocol.RuntimeProtocol.TurnStarted, Runtime.Protocol.RuntimeProtocol.Taken],
                fromStart: true, until), until);
        while (await handle.ReadThroughAsync(watch, service.historyThrough).WaitAsync(until) is { } read)
            service.Apply(read, replay: true);
        // A staffing receipt stays open until the start. The task's staffing state
        // excludes a second claim without blocking edits or notes on the group.
        await service.writes.RetryAsync(() => handle.DeclareAndJoinAsync(Member.Name, Member.Served, int.MaxValue, lease, until: until), until);
        return service;
    }

    // A commit must be visible to the next call, even if that call is already
    // waiting. Read through the commit on the same watch as Delivery. Keep the
    // work triggered by those reads in inbox order, especially Stop before dispatch.
    readonly Queue<(Read Read, string? Settle)> inbox = [];
    Task<Read?>? next;

    void Apply(Read read, bool replay)
    {
        var message = read.Message.Message;
        if (read.Receipt != 0) inbox.Enqueue((read, null));
        else if (RepositoryMap.Watched.Contains(message.Kind))
        {
            map.Apply(message);
            if (!replay && message.Kind == ConfigurationService.Changed && StarterFact(message) is not null) inbox.Enqueue((read, null));
        }
        else if (ReadingFact(read, replay)) return;
        else if (message.Kind is CopiesService.Take or Start)
        {
            if (replay && message.Key is { } key && attempts.TryGetValue(key, out var call)
                && call.Kind == message.Kind && call.Sender == read.Message.From)
                attempts[key] = (call.Kind, call.Sender, message);
        }
        else if (Board.Watched.Contains(message.Kind) || DispatchFacts.Contains(message.Kind))
        {
            Fold(read.Message, replay);
            if (message.Kind == Checking && board[message.Subject] is { Plain: true, Part: false } plain) Seat(plain, replay);
            if (replay) return;
            if (message.Kind is DeliveryService.Finished or DeliveryService.ReadBack) inbox.Enqueue((read, message.Subject));
            else if (message.Kind is Staffing or Copied or Made or Enrolled or Offered or Returning or Checking) inbox.Enqueue((read, null));
        }
        else if (Observe(SessionFact.Read(message), read.Pos, read.Message.Seq) is { } id && !replay)
            inbox.Enqueue((read, id));
    }

    async Task<long> ReadOneAsync()
    {
        var read = await (next ??= Handle.ReadAsync()) ?? throw new ObjectDisposedException(nameof(Handle));
        next = null;
        Apply(read, replay: false);
        return read.Message.Seq;
    }

    public async Task RunAsync()
    {
        try
        {
            foreach (var seat in readings.Values) pending.Add(ReadAsync(seat));
            foreach (var task in board.All.ToArray()) await RecoverAsync(task);
            attempts.Clear();
            while (true)
            {
                if (!inbox.TryDequeue(out var item))
                {
                    next ??= Handle.ReadAsync();
                    if (pending.Count > 0 && await Task.WhenAny([next, .. pending]) is { } completed && completed != next)
                    {
                        pending.Remove(completed);
                        if (completed is Task<Outcome> call) await FinishAsync(await call);
                        else await completed;
                    }
                    else await ReadOneAsync();
                    continue;
                }
                var (read, settle) = item;
                using var attachment = read.Attachment;
                if (settle is not null) await SettleAsync(settle);
                else if (read.Receipt == 0 && read.Message.Message.Kind == ConfigurationService.Changed) await NoteStarterAsync(read.Message.Message);
                else if (read.Receipt == 0) await DispatchAsync(read.Message.Message.Subject, read.Message.Seq);
                else if (!read.Request) await NoticeAsync(read);
                else
                {
                    try { await ServeAsync(read); }
                    catch (Exception error) when (error is JsonException or ArgumentException or Refusal or OperationCanceledException)
                    {
                        await RefuseAsync(read, error.Message, (error as Refusal)?.Code);
                    }
                }
            }
        }
        catch (ObjectDisposedException) { }
        finally
        {
            closing.Cancel();
            foreach (var item in inbox) item.Read.Attachment?.Dispose();
            foreach (var claim in claims.Values) claim.Stop();
            try { await Task.WhenAll(pending); }
            catch (OperationCanceledException) { }
            catch (ObjectDisposedException) { }
            closing.Dispose();
        }
    }

    sealed class Refusal(string reason, string? code = null) : Exception(reason)
    {
        public string? Code => code;
    }

    Task RefuseAsync(Read read, string reason, string? code = null) => writes.RetryAsync(() =>
        Handle.Acknowledge(read.Receipt, new(Refused, read.Message.Message.Subject)
            { Text = reason, Attrs = code is null ? Attrs.None : Attrs.None.With("work", code) }));

    // A file's text is kept as given, an empty one included; only its name needs words.
    static void CheckWords(JsonElement value, bool files = false)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var field in value.EnumerateObject().Where(f => !(files && f.Name == "text"))) CheckWords(field.Value, field.Name == "materials");
                break;
            case JsonValueKind.Array:
                if (!files && value.GetArrayLength() == 0) throw new Refusal("Give at least one item.");
                foreach (var item in value.EnumerateArray()) CheckWords(item, files);
                break;
            case JsonValueKind.String when string.IsNullOrWhiteSpace(value.GetString()):
                throw new Refusal("Give nonblank words.");
        }
    }

    async Task ServeAsync(Read read)
    {
        var message = read.Message.Message;
        if (read.Group != Member.Name || !Member.Served.Contains(message.Kind))
            throw new Refusal("Send a Work door request as a broadcast.");
        var name = message.Kind[4..^2];
        var input = JsonElement.Parse(message.Body, new JsonDocumentOptions { AllowDuplicateProperties = false });
        Doors[name].ValidateInput(input);
        CheckWords(input);
        string Field(string key) => input.GetProperty(key).GetString()!;
        var author = Services.From(read.Sender!);
        var seq = read.Message.Seq;
        var id = seq.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var session = author.StartsWith(SessionPrefix, StringComparison.Ordinal) ? author[SessionPrefix.Length..] : null;
        var family = session is null ? null : FamilyAt(session, read.Pos);
        var own = family?.End <= read.Pos ? null : family;
        // The holder's close ends its claim. Helpers still belong to the retrospective.
        if (family?.Review is not null && (own is null || name != "status" ||
            input.TryGetProperty("task", out _) && Field("task") != own.Task))
            throw new Refusal("A retrospective may report only on its own task.");
        if (input.TryGetProperty("repository", out _)) Place.RequireRepository(read.Sender!, Field("repository"));
        if (name == "requirements")
        {
            if (author != Person) throw new Refusal("Only the person can preview a checkout.");
            pending.Add(RequirementsAsync(read, new(Field("folder"), id, Field("branch"))));
            return;
        }
        if (name == "board")
        {
            // What works in the repository, parts handed to it included; a part sent elsewhere answers to its lead, not to this board.
            await AnswerAsync(read, board.Heads(Field("repository")).SelectMany(board.Line));
            return;
        }
        Message change;
        if (name is "open" or "retrospective")
        {
            var item = name == "open" ? RequestItem(input, author) : ReviewItem(read, input);
            change = Opening(id, item);
            // Accept the opening and automatic start together. An agent opening a registered task still needs a claim.
            if (item.Plain || item.Retrospective is not null || author == Person && message.Attrs["start"] is Value.Text { V: "true" })
            {
                var opened = board.After(change);
                if (item.Retrospective is not null) opened = opened with { Status = "staffing" };
                await AnswerAsync(read, opened, change, new(Staffing, id) { Text = name });
                return;
            }
        }
        else
        {
            id = input.TryGetProperty("task", out _) ? Field("task") : own?.Task ?? throw new Refusal("Name a task.");
            var task = board.Find(id) ?? throw new Refusal($"No task {id}.");
            // A lead steers what it split or handed out, wherever that works, through its own live claim (its helpers act for it).
            var lead = Board.Steering.Contains(name) && board.Leads(own?.Root, task);
            // Otherwise a project's sessions are bound by their place; plain work, with no repository to name, by the session's own claim.
            if (!lead && !task.Plain) Place.RequireRepository(read.Sender!, task.Repository);
            else if (!lead && session is not null && own?.Task != task.Id) throw new Refusal("Use your own work.");
            if ((name is "land" or "status" || Board.Steering.Contains(name)) && message.Attrs["tree"] is Value.Text seen &&
                seen.V != task.Version.ToString(System.Globalization.CultureInfo.InvariantCulture))
                throw new Refusal("The task tree changed. Review the current outcome.", "changed");
            switch (name)
            {
                case "split" or "wait" when session is not null && (task.Holder is null || task.Holder != own?.Root):
                    throw new Refusal("Use your own live claim.");
                // A lead still in the turn that handed parts out can hand out more.
                case "split" when task.Editable || task is { Paused: false, Status: "waiting", Holder: not null, Yielding: true }:
                    await SplitAsync(read, task, input);
                    return;
                case "wait" when task.Editable:
                    await WaitAsync(read, task, input);
                    return;
                case "pause" or "resume" or "stop" or "redirect":
                    if (author != Person && !lead) throw new Refusal("Only the person, or the holder of a task this one was split from, can steer it.");
                    await SteerAsync(read, task, name, input, author);
                    return;
                case "land" when author == Person && task.CanLand:
                    change = CheckingTask(WithDependencies(task), task.LastSession!) with { Re = seq };
                    break;
                case "learn":
                    await LearnAsync(read, task, input, author, session);
                    return;
                case "note":
                    change = new(Noted, id) { Body = JsonSerializer.Serialize(new Note(author, Field("text"), Seat: Services.Seat(read)), Wire) };
                    break;
                case "status" when !input.TryGetProperty("status", out _):
                    await AnswerAsync(read, task);
                    return;
                case "status" when task.Paused:
                    throw new Refusal("Resume the task first.", "paused");
                case "status" when Field("status") == "abandoned" && task.CanAbandon && session is null:
                    change = new(dispatch[id].Copy is null ? Changed : Returning, id) { Body = "abandoned" };
                    break;
                case "status":
                    if (task.Status == "abandoned") throw new Refusal("Abandonment is final.");
                    if (!task.WaitingFor.IsEmpty && Field("status") != "abandoned") throw new Refusal("The task is still waiting.");
                    if (task.Holder is null || session is not null && own?.Root != task.Holder)
                        throw new Refusal("Report progress on a live claim of your own.");
                    change = new(Changed, id) { Body = Field("status") };
                    break;
                case "claim" when task.Settling:
                    throw HelpersBusy();
                case "claim" when task.Claimable:
                    await RecordAsync(new(Staffing, id) { Re = seq, Attrs = Services.Authored(Attrs.None, read) });
                    BeginClaim(id, read);
                    return;
                default:
                    throw new Refusal($"Task {id} is already {task.DisplayState}.", task.Paused ? "paused" : null);
            }
        }
        await AnswerAsync(read, board.After(change), change);
        if (change.Kind == Returning) await SettleAsync(id);
    }

    // A preview never holds the board reader or pins the subsequent submission.
    async Task RequirementsAsync(Read read, CopyRequest source)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(read.Ended, closing.Token);
        try
        {
            var tip = await new CopyClient(Handle).CandidateAsync(source, source.Branch, source.Task, writes.Deadline, stop.Token);
            var checks = Check.Declared(tip.Declaration);
            await AnswerAsync(read, new { tip.Head, checks });
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        catch (Exception error) when (error is CopyRefusedException or JsonException or ArgumentException)
        {
            await RefuseAsync(read, error.Message);
        }
    }

    BoardItem WithDependencies(BoardItem item)
    {
        if (item.Plain || item.Unmade) return item;
        var report = map.Impact(item.Repository, item.Workspace, StartBrief(item));
        return item with { Affected = report?.Affected ?? [item.Repository],
            Coverage = report is null ? default : new(report.Coverage.Analysed, report.Coverage.Failure) };
    }

    /// <summary>The roles plain work runs when the person names none: settings the person owns, never a built-in team.</summary>
    public const string WriterRole = "writer", ReaderRole = "reader";

    /// <summary>The role project work runs when the person names none: the builder starter, as plain work's is the writer.</summary>
    public const string BuilderRole = "builder";

    // The files an open or a change hands over, each under a name of its own within the batch; their source is whoever sent them.
    static System.Collections.Immutable.ImmutableList<Material>? Supplied(JsonElement input)
    {
        if (!input.TryGetProperty("materials", out var given)) return null;
        var files = given.Deserialize<Material[]>(Wire)!;
        if (files.GroupBy(f => f.Name, StringComparer.Ordinal).FirstOrDefault(g => g.Count() > 1) is { } twice)
            throw new Refusal($"Two materials in this batch are named {twice.Key}. Nothing was changed. Give each file once, under a name of its own.");
        return [.. files];
    }

    /// <summary>A short title for a request that came without a name, on the board or in the session list.</summary>
    public static string TitleOf(string brief)
    {
        var line = brief.TrimStart().Split('\n', 2)[0].Trim();
        return line.Length <= 60 ? line : line[..60] + "…";
    }

    // Where work in a repository is done: the person's registration of it, its folder, main line and workspace.
    Repository Registration(string repository) => map.Repositories.Contains(repository) ? map.Registration(repository)
        : throw new Refusal($"{repository} is not a registered repository. Register it in Settings (its repositoryFolder) first.");

    // An opened task's folder and branch are its repository's registration: the folder and the main line. One given must be the same.
    BoardItem RequestItem(JsonElement input, string author)
    {
        var given = input.Deserialize<BoardItem>(Wire)!;
        var repository = given.Repository;
        var item = given with { Title = given.Title ?? TitleOf(given.Brief), Role = given.Role ?? (repository is null ? WriterRole : BuilderRole),
            Materials = Material.Replaced([], Supplied(input) ?? [], author) };
        if (repository is null) return item with { Repository = "", Folder = "", Branch = "", Affected = [] };
        var registration = Registration(repository);
        if (item.Folder is { } folder && !registration.At(folder, folders))
            throw new Refusal($"{repository} is registered at {registration.Folder}, not {folder}. Leave the folder out or change the registration.");
        if (item.Branch is { } branch && branch != registration.Line)
            throw new Refusal($"{repository} is registered with main line {registration.Line}, not {branch}. Leave the branch out or change the registration.");
        return item with { Folder = registration.Folder, Branch = registration.Line, Workspace = item.Workspace ?? registration.Workspace };
    }

    Message Opening(string id, BoardItem item) => new(Opened, id)
        { Body = JsonSerializer.Serialize(WithDependencies(item), Wire) };

    Task AnswerAsync(Read read, object result, params Message[] changes) =>
        CommitAsync([.. changes.Select(c => c with
        {
            Re = read.Message.Seq, Attrs = Services.Authored(c.Attrs, read),
        })], read, new(Done, read.Message.Message.Subject) { Text = JsonSerializer.Serialize(result, Wire) });

    Task RecordAsync(Message change) => CommitAsync([change]);

    // The last dependency, wake and obligation to notify the holder share
    // one commit. The watch orders dispatch behind already admitted stops.
    async Task CommitAsync(Message[] changes, Read? read = null, Message? reply = null)
    {
        var messages = changes.SelectMany(Effects).ToArray();
        var stopped = messages.Where(m => m.Kind == Noted && board.After(m).Notes[0].Stops)
            .Select(m => m.Subject).ToArray();
        Task<Sent[]> SendAsync()
        {
            using var unit = Handle.BeginUnit();
            foreach (var message in messages) unit.Send(message);
            if (messages is [{ Kind: Retrying } retry, ..])
                unit.Send(new(Due, retry.Subject) { About = Handle.Consumer, Due = writes.Clock.GetUtcNow() + writes.Backoff }, re: 0);
            foreach (var id in stopped)
                foreach (var call in dispatch[id].Owed) unit.Withdraw(call.Key);
            if (read is not null) unit.Acknowledge(read.Receipt, reply);
            return unit.CommitAsync();
        }
        var sent = await writes.RetryAsync(SendAsync);
        if (sent.FirstOrDefault(s => s.Verdict is Verdict.Denied or Verdict.Unread) is { } refused)
        {
            // Withdrawal can undo the reply but cannot undo an accepted start.
            if (changes is [{ Kind: Claimed } claim] && sent[0].Verdict == Verdict.Undone)
                await RecordAsync(claim);
            else throw new Refusal(refused.Reason ?? "Could not commit the task.");
            return;
        }
        if (messages.Length > 0)
        {
            var last = sent[messages.Length - 1].Seq;
            while (await ReadOneAsync() != last) { }
        }
        foreach (var id in stopped)
            if (board[id].Status == "staffing" && !InFlight(dispatch[id].Owed.Single()))
                await UnstaffedAsync(board[id]);
            else if (board[id] is { Part: true, Holder: null, Status: "ready" or "waiting" or "readyToLand" or "person" }) await SettleAsync(id);
            else if (dispatch[id].Owed is [{ Kind: DeliveryService.Prove } proof])
            {
                // The keyed request has ended. Collect its recorded answer even if
                // the stop was ahead of the acceptance notice on our reader.
                var seq = active.Single(a => a.Value.Call == proof).Key;
                active.Remove(seq);
                await DispatchAsync(id, proof.Id, replay: true);
            }
    }
}
