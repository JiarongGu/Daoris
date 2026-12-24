using System.Text.Json;
using Daoris.Configuration;
using Daoris.Copies;
using Daoris.Delivery;
using Daoris.Kernel;
using Daoris.Map;
using Daoris.Runtime;
using static Daoris.Runtime.Protocol.RuntimeProtocol;
using static Daoris.Work.Team;
using static Daoris.Work.WorkProtocol;
using Call = Daoris.Work.Team.Call;

namespace Daoris.Work;

/// <summary>The shell around the team's rules (<see cref="Team"/>): it answers the doors, commits what they decide in one unit with everything that
/// follows, sends the calls that are owed and waits for their answers. It decides nothing about the work itself.</summary>
public sealed partial class WorkService
{
    readonly RecordWrites writes;
    readonly Team team = new();
    Board board => team.Board;
    RepositoryMap map => team.Map;
    Handle Handle => writes.Handle;
    static JsonSerializerOptions Wire => JsonSerializerOptions.Web;
    readonly StringComparer folders;
    WorkService(RecordWrites writes, StringComparer folders) => (this.writes, this.folders) = (writes, folders);

    public static async Task<WorkService> OpenAsync(Handle handle, TimeSpan lease, TimeProvider clock, StringComparer folders, CancellationToken until)
    {
        var service = new WorkService(new(handle, clock, lease, TimeSpan.FromMilliseconds(100)), folders);
        const string watch = "work.facts";
        service.historyThrough = await service.writes.RetryAsync(() => handle.DeclareAndJoinAsync(watch,
            [.. Board.Watched.Union(Vital).Union(OpenCards.Watched).Union(RepositoryMap.Watched), DeliveryService.Reading, ReadRoom, CopiesService.Take, Start],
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
    // The parts whose conversation goes on again, or is over, with their words still to be given to it.
    readonly Queue<string> waking = [];

    void Apply(Read read, bool replay)
    {
        var message = read.Message.Message;
        if (read.Receipt != 0) inbox.Enqueue((read, null));
        else if (OpenCards.Watched.Contains(message.Kind)) stirred |= cards.Fold(read.Message) is not null;
        else if (SessionFact.Watched.Contains(message.Kind)) Hear(read, SessionFact.Read(message), replay);
        else
        {
            stirred = true;
            if (RepositoryMap.Watched.Contains(message.Kind))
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
            else
            {
                Fold(read.Message, replay);
                if (message.Kind == Checking && board[message.Subject] is { Plain: true, Part: false } plain) Seat(plain, replay);
                if (replay) return;
                // A reader's verdict decides plain work. In a project Delivery decides with it.
                if (message.Kind == DeliveryProtocol.Finished || message.Kind == DeliveryProtocol.ReadBack && board[message.Subject].Plain) inbox.Enqueue((read, message.Subject));
                else if (message.Kind is Staffing or Copied or Made or Enrolled or Offered or Returning or Checking) inbox.Enqueue((read, null));
            }
        }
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
            foreach (var seat in readings.Values.Concat(earlier.Values)) pending.Add(ReadAsync(seat));
            foreach (var task in board.All.ToArray()) await RecoverAsync(task);
            attempts.Clear();
            while (true)
            {
                if (waking.TryDequeue(out var part))
                {
                    await HandBackAsync(part);
                    continue;
                }
                if (!inbox.TryDequeue(out var item))
                {
                    next ??= Handle.ReadAsync();
                    Wake();
                    if (pending.Count > 0 && await Task.WhenAny([next, .. pending]) is { } completed && completed != next)
                    {
                        pending.Remove(completed);
                        if (completed is Task<Outcome> call) await FinishAsync(await call);
                        else if (completed is Task<Brought> arrived) await TakeAsync(await arrived);
                        else if (completed == bell) await TellAsync();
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
        var author = Services.From(read.Sender!);
        Team.Asked(name, author == Person).ValidateInput(input);
        CheckWords(input);
        if (name == "status" && input.TryGetProperty("colleagues", out var asks) && asks.GetBoolean())
        {
            if (input.EnumerateObject().Count() > 1) throw new Refusal("Ask for colleagues by itself.");
            await CommitAsync([], read, _ => new(Done, message.Subject) { Text = Mate.Listed(read.Sender) });
            return;
        }
        // Said before anything is handed out, with who there is. A start would only find it out later.
        foreach (var part in name == "split" ? input.GetProperty("children").EnumerateArray() : name is "open" or Reassigned ? [input] : Enumerable.Empty<JsonElement>())
            if (part.TryGetProperty("companion", out var who) && Mate.Missing(read.Sender, who.GetString()!) is { } nobody) throw new Refusal(nobody + " Nothing was handed out.");
        string Field(string key) => input.GetProperty(key).GetString()!;
        var seq = read.Message.Seq;
        var id = seq.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var session = author.StartsWith(SessionPrefix, StringComparison.Ordinal) ? author[SessionPrefix.Length..] : null;
        var family = session is null ? null : FamilyAt(session, read.Pos);
        var own = family?.End <= read.Pos ? null : family;
        // The holder's close ends its claim. Helpers still belong to the retrospective.
        if (family?.Review is not null && (own is null || name != "status" ||
            input.TryGetProperty("task", out _) && Field("task") != own.Task))
            throw new Refusal("A retrospective may report only on its own task.");
        if (input.TryGetProperty("repository", out _)) Places.RequireRepository(read.Sender!, Field("repository"));
        if (name == "requirements")
        {
            if (author != Person) throw new Refusal("Only the person can preview a checkout.");
            pending.Add(RequirementsAsync(read, new(Field("folder"), id, Field("branch"))));
            return;
        }
        if (name == "board")
        {
            // What works there, parts handed to it included; a part sent elsewhere answers to its lead, not to this board.
            var stands = PlaceOf(read);
            var heads = Listed(input, stands);
            var folder = Speaking(session)?.Folder ?? (own?.Task is { } at && board.Find(at) is { InPlace: true } work ? work.Folder : null);
            await AnswerAsync(read, _ => heads().Where(t => stands is null || Here(t, stands, folder)).SelectMany(board.Line).Select(Shown));
            return;
        }
        var talk = name == "split" ? Handing(input, session, own?.Task) : own is null ? Speaking(session) : null;
        var after = name == "status" && input.TryGetProperty("after", out _) ? Field("after") : null;
        var unfinished = name == "status" && input.TryGetProperty("unfinished", out var left) && left.GetBoolean();
        if (after is not null && !unfinished) throw new Refusal("after goes on in the list of what is unfinished. Give it with unfinished true.");
        if (unfinished)
        {
            if (input.EnumerateObject().Any(f => f.Name is not ("unfinished" or "after"))) throw new Refusal("Ask for what is unfinished by itself.");
            if (talk is null) throw new Refusal("Only an agent in conversation with the person is told what is unfinished here. Go on with your own work.");
            await CommitAsync([], read, _ => new(Done, message.Subject) { Text = Unfinished(talk, read.Sender, after) });
            return;
        }
        // An agent hands on what its own task holds, or its conversation. The person's part takes the files of the task it is split from.
        var giver = talk is not null ? Lead(talk) : own?.Task is { } held ? board.Find(held) : null;
        if (Files(read, input, session, giver) is not { } files) return;
        Message change;
        if (name is "open" or "retrospective")
        {
            var item = name == "open" ? RequestItem(input, author, giver, files, PlaceOf(read) ?? new()) : team.ReviewItem(input, PlaceOf(read));
            change = team.Opening(id, item, author);
            // Accept the opening and automatic start together. An agent opening a registered task still needs a claim.
            if (item.Plain || item.Retrospective is not null || author == Person && message.Attrs["start"] is Value.Text { V: "true" })
            {
                await AnswerAsync(read, id, change, new(Staffing, id) { Text = name });
                return;
            }
        }
        else if (name == "learn" && Conversing(input, session) is { } conversation)
        {
            await LearnAsync(read, conversation, input, author);
            return;
        }
        else if (name == "split" && talk is not null)
        {
            var parts = team.HandOut(giver!, input, seq, Delegates(read), author, files);
            await AnswerAsync(read, then => parts.Where(p => p.Kind == WorkProtocol.Opened).Select(p => then[p.Subject]), parts);
            return;
        }
        // A conversation holds no task. What it can read without naming one is what it has out.
        else if (name == "status" && talk is not null && input.EnumerateObject().All(f => f.Name is not ("task" or "status")))
        {
            await AnswerAsync(read, _ => board.HandedOutBy(talk.Session).Select(Shown));
            return;
        }
        else
        {
            id = input.TryGetProperty("task", out _) ? Field("task") : own?.Task ?? throw new Refusal("Name a task.");
            var task = board.Find(id) ?? throw new Refusal($"No task {id}.");
            // A lead reads and steers what it handed out, wherever that works, through its own live claim (its helpers act for it).
            var reads = name == "status" && !input.TryGetProperty("status", out _);
            var lead = (reads || name == Reassigned || Board.Steering.Contains(name)) && board.Leads(own?.Root ?? talk?.Session, task);
            // Otherwise a project's sessions are bound by their place; plain work, with no repository to name, by the session's own claim.
            if (!lead && !task.Plain) Places.RequireRepository(read.Sender!, task.Repository);
            else if (!lead && session is not null && own?.Task != task.Id && !((reads || name == Reassigned) && Near(task, talk))) throw new Refusal("Use your own work.");
            if ((name is "land" or "accept" or "status" or Reassigned || Board.Steering.Contains(name)) && message.Attrs["tree"] is Value.Text seen &&
                seen.V != task.Version.ToString(System.Globalization.CultureInfo.InvariantCulture))
                throw new Refusal("The task tree changed. Review the current outcome.", "changed");
            switch (name)
            {
                case "split" or "wait" when session is not null && (task.Holder is null || task.Holder != own?.Root):
                    throw new Refusal("Use your own live claim.");
                case "split" when task.Editable:
                    var parts = team.HandOut(task, input, seq, Delegates(read), author, files);
                    await AnswerAsync(read, then => parts.Where(p => p.Kind == WorkProtocol.Opened).Select(p => then[p.Subject]), parts);
                    return;
                case "wait" when task.Editable:
                    await AnswerAsync(read, id, team.Wait(task, input) is { } wait ? [wait] : []);
                    return;
                case "pause" or "resume" or "stop" or "redirect":
                    if (author != Person && !lead) throw new Refusal("Only the person, or the holder of a task this one was handed out from, can steer it.");
                    var steers = team.Steer(task, name, input, author, Services.Seat(read), giver, files);
                    await AnswerAsync(read, then => steers.Select(c => then[c.Subject]), steers);
                    return;
                case Reassigned:
                    await ReassignAsync(read, task, input, author, talk, lead, own is not null && own.Root == task.Holder);
                    return;
                case "land" when author == Person && task.CanLand:
                    change = team.Submitted(task, task.LastSession!) with { Re = seq };
                    break;
                case Accepting when author == Person && task.CanAccept:
                    change = Noting(id, new(author, "", Accepting, Services.Seat(read)));
                    break;
                case "learn":
                    await LearnAsync(read, task, input, author, session);
                    return;
                case "note":
                    change = Noting(id, new(author, Field("text"), Seat: Services.Seat(read)));
                    break;
                case "status" when reads:
                    await AnswerAsync(read, _ => Shown(task));
                    return;
                case "status" when task.Paused:
                    throw new Refusal("Resume the task first.", "paused");
                case "status" when Field("status") == "abandoned" && task.CanAbandon && session is null:
                    change = team.Back(task);
                    break;
                case "status":
                    if (task.Status == "abandoned") throw new Refusal("Abandonment is final.");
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
        await AnswerAsync(read, id, change);
    }

    // Where an agent works. The person works nowhere in particular, so theirs is none.
    static Place? PlaceOf(Read read) => read.Sender!.Attrs["place"] is Value.Texts at ? Place.FromNames(at.V) : read.Sender.Parent is null ? null : new();

    // The board asked for: a repository's, or that of a project without one, by its workspace or one of its rooms. An agent's own is the one it means
    // when it names none, and the only one it reads. The person who names none is given all work with no repository.
    Func<IEnumerable<BoardItem>> Listed(JsonElement input, Place? place)
    {
        string? Given(string name) => input.TryGetProperty(name, out var value) ? value.GetString() : null;
        var (repository, workspace, room) = (Given("repository") ?? place?.Repository, Given("workspace"), Given("room"));
        if (repository is not null)
            return workspace is null && room is null ? () => board.Heads(repository) : throw new Refusal("A repository has its own board. Leave out the workspace and the room.");
        if (place is not null && workspace is not null && workspace != place.Workspace) throw new Refusal("Read your own project's board.");
        workspace ??= place?.Workspace;
        if (NoRoom(room, workspace, null) is { } amiss) throw amiss;
        return place is null && workspace is null ? () => board.Heads("") : () => board.Heads(workspace, room);
    }

    // Whom the sender's role lets it hand work to.
    static IReadOnlyList<string> Delegates(Read read) => read.Sender!.Attrs["delegates"] is Value.Texts named ? named.V : [];

    // The conversation a split is handed out from where no task is meant: the one named, or the agent's own.
    Conversation? Handing(JsonElement input, string? session, string? held)
    {
        var tasked = input.TryGetProperty("task", out _);
        if (!input.TryGetProperty("session", out var named)) return tasked || held is not null ? null : Speaking(session);
        if (tasked) throw new Refusal("Name the task or the conversation the parts are handed out from, not both.");
        var id = named.GetString()!;
        var conversation = Speaking(id);
        if (session is not null && conversation?.Session != board.RootOf(session)) throw new Refusal("Hand work out only from your own conversation.");
        if (conversation is null) throw new Refusal($"{id} is no conversation opened directly. Name the task it works on.");
        return conversation.Over ? throw new Refusal("This conversation is over, so nothing could come back to it. Nothing was handed out.", "stopping") : conversation;
    }

    // A preview never holds the board reader or pins the subsequent submission.
    async Task RequirementsAsync(Read read, CopyRequest source)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(read.Ended, closing.Token);
        try
        {
            var tip = await new CopyClient(Handle).CandidateAsync(source, source.Branch, source.Task, writes.Deadline, stop.Token);
            var checks = Check.Declared(tip.Declaration);
            await AnswerAsync(read, _ => new { tip.Head, checks });
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        catch (Exception error) when (error is CopyRefusedException or JsonException or ArgumentException)
        {
            await RefuseAsync(read, error.Message);
        }
    }

    /// <summary>The roles plain work runs when the person names none: settings the person owns, never a built-in team.</summary>
    public const string WriterRole = "writer", ReaderRole = "reader";

    /// <summary>The role project work runs when the person names none: the builder starter, as plain work's is the writer.</summary>
    public const string BuilderRole = "builder";

    // Where work in a repository is done: the person's registration of it, its folder, main line and workspace.
    Repository Registration(string repository) => map.Repositories.Contains(repository) ? map.Registration(repository)
        : throw new Refusal($"{repository} is not a registered repository. Register it in Settings (its repositoryFolder) first.");

    // An opened task's folder and branch are its repository's registration: the folder and the main line. One given must be the same.
    BoardItem RequestItem(JsonElement input, string author, BoardItem? from, IReadOnlyDictionary<string, KeptFile> files, Place here)
    {
        var given = input.Deserialize<BoardItem>(Wire)!;
        var repository = given.Repository;
        var item = given with { Title = given.Title ?? TitleOf(given.Brief), Role = given.Role ?? (repository is null ? WriterRole : BuilderRole),
            Materials = Material.Replaced([], Supplied(input, from, files) ?? [], author),
            // An agent that names a room alone means one of the workspace it works in.
            Room = given.Room?.Trim(),
            Workspace = given.Workspace ?? (given.Room is null ? null : here.Workspace) };
        if (NoRoom(item.Room, item.Workspace, repository) is { } amiss) throw amiss;
        // The person can point plain work at a folder of their own. An agent hands files on by name and never points another at a folder.
        if (repository is null) return item with { Repository = "", Folder = author == Person ? given.Folder?.Trim() ?? "" : "", Branch = "", Affected = [] };
        var registration = Registration(repository);
        if (item.Folder is { } folder && !registration.At(folder, folders))
            throw new Refusal($"{repository} is registered at {registration.Folder}, not {folder}. Leave the folder out or change the registration.");
        if (item.Branch is { } branch && branch != registration.Line)
            throw new Refusal($"{repository} is registered with main line {registration.Line}, not {branch}. Leave the branch out or change the registration.");
        return item with { Folder = registration.Folder, Branch = registration.Line, Workspace = item.Workspace ?? registration.Workspace };
    }

    Task AnswerAsync(Read read, string task, params Message[] changes) => AnswerAsync(read, then => then[task], changes);

    // The answer tells the work as it stands once the changes and what follows from them are on the record.
    Task AnswerAsync(Read read, Func<Board, object> result, params Message[] changes) =>
        CommitAsync([.. changes.Select(c => c with { Re = read.Message.Seq, Attrs = Services.Authored(c.Attrs, read) })], read,
            then => new(Done, read.Message.Message.Subject) { Text = JsonSerializer.Serialize(result(then), Wire) });

    Task RecordAsync(Message change) => CommitAsync([change]);

    // What changed and everything that follows share one commit. The watch orders dispatch behind already admitted stops.
    async Task CommitAsync(Message[] changes, Read? read = null, Func<Board, Message>? reply = null)
    {
        var plan = team.Following(changes, InFlight);
        var messages = plan.Messages;
        var stopped = messages.Where(m => m.Kind == Noted && JsonSerializer.Deserialize<Note>(m.Body, Wire)!.LetsGo).Select(m => m.Subject).ToArray();
        Task<Sent[]> SendAsync()
        {
            using var unit = Handle.BeginUnit();
            foreach (var message in messages) unit.Send(message);
            if (messages is [{ Kind: Retrying } retry, ..])
                unit.Send(new(Due, retry.Subject) { About = Handle.Consumer, Due = Board.NextTryOf(retry) }, re: 0);
            foreach (var id in stopped)
                foreach (var call in Owed(id)) unit.Withdraw(call.Key);
            if (read is not null) unit.Acknowledge(read.Receipt, reply!(plan.Board));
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
        if (messages.Count > 0)
        {
            var last = sent[messages.Count - 1].Seq;
            while (await ReadOneAsync() != last) { }
        }
        foreach (var id in stopped)
            // Somebody else's start can be due already in the same commit, and it stands.
            if (board[id] is { Status: "staffing", LettingGo: true } && !InFlight(Owed(id).Single().Id)) await UnstaffedAsync(board[id]);
            else if (Owed(id) is [{ Kind: DeliveryService.Prove } proof])
            {
                // The keyed request has ended. Collect its recorded answer even if
                // the stop was ahead of the acceptance notice on our reader.
                var seq = active.Single(a => a.Value.Call == proof).Key;
                active.Remove(seq);
                await DispatchAsync(id, proof.Id, replay: true);
            }
    }

    IReadOnlyList<Call> Owed(string task) => team.Job(task)!.Owed;

    // The longer a call has been failing, the longer it is left before the next try, though never past half a lease. What recovers is taken up
    // soon after it does, and what does not recover costs little. A copy that is refused is left at least as long as Delivery leaves one.
    DateTimeOffset NextTry(BoardItem.Failure? prior, int alike)
    {
        var now = writes.Clock.GetUtcNow();
        var wait = prior is null ? writes.Backoff : (now - prior.Since) / 8;
        if (writes.Pause(alike) is var pause && wait < pause) wait = pause;
        return now + (wait > writes.Lease / 2 ? writes.Lease / 2 : wait);
    }
}
