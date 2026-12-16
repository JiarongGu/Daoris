using System.Text.Json;
using Daoris.Configuration;
using Daoris.Copies;
using Daoris.Hal.Protocol;
using Daoris.Kernel;
using Daoris.Runtime;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Work;

public sealed partial class WorkService
{
    readonly RecordWrites writes;
    readonly Board board = new();
    readonly Dictionary<string, Attempt> interrupted = [];
    readonly List<Task<CopyFact>> pending = [];
    readonly CancellationTokenSource stopping = new();
    Handle Handle => writes.Handle;
    static JsonSerializerOptions Wire => JsonSerializerOptions.Web;
    WorkService(RecordWrites writes) => this.writes = writes;
    public static IReadOnlyDictionary<string, Door> Doors => field ??= ReadDoors();

    static IReadOnlyDictionary<string, Door> ReadDoors()
    {
        using var reader = new StreamReader(typeof(WorkService).Assembly.GetManifestResourceStream("Daoris.Work.Doors.json")!);
        return SettingsFile.Read(new(Member), reader.ReadToEnd(), Scope.Machine).Doors;
    }

    public static async Task<WorkService> OpenAsync(Handle handle, TimeSpan lease, TimeProvider clock, CancellationToken until)
    {
        var service = new WorkService(new(handle, clock, lease, TimeSpan.FromMilliseconds(100)));
        const string watch = "work.facts";
        service.replayThrough = await service.writes.RetryAsync(() => handle.DeclareAndJoinAsync(watch,
            [.. Member.Publications, Requested, Closed, Became, CopiesService.Take, Start], fromStart: true, until), until);
        while (await handle.ReadThroughAsync(watch, service.replayThrough).WaitAsync(until) is { } read)
        {
            var message = read.Message.Message;
            if (message.Kind is CopiesService.Take or Start)
            {
                foreach (var attempt in service.interrupted.Values)
                    if (attempt.Sent(read.Message)) attempt.Request = message;
            }
            else if (Member.Publications.Contains(message.Kind))
            {
                if (message.Kind == Staffing)
                    service.interrupted.Add(message.Subject, new(service.board.Find(message.Subject)!, read.Message.From, message.Re!.Value));
                if (message.Kind is Claimed or Released or Returning) service.interrupted.Remove(message.Subject);
                service.Fold(message, read.Message.Seq);
            }
            else service.Observe(SessionFact.Read(message), read.Pos);
        }
        // A staffing receipt stays open until the start. The task's staffing state
        // excludes a second claim without blocking edits or notes on the group.
        await service.writes.RetryAsync(() => handle.DeclareAndJoinAsync(Member.Name, Member.Served, int.MaxValue, lease, until: until), until);
        return service;
    }

    // One reader orders claims and edits with the runtime's observations. Replay consumes
    // Work facts from the watch. Live writes fold at commit, before even an already queued call.
    public async Task RunAsync()
    {
        try
        {
            foreach (var attempt in interrupted.Values) await RecoverAsync(attempt);
            interrupted.Clear();
            foreach (var task in board.All) await SettleAsync(task.Id);
            Task<Read?>? next = null;
            while (true)
            {
                next ??= Handle.ReadAsync();
                if (pending.Count > 0 && await Task.WhenAny([.. pending, next]) is Task<CopyFact> completed)
                {
                    pending.Remove(completed);
                    switch (await completed)
                    {
                        case Taken taken: await FinishAsync(taken); break;
                        case Retry retry: await ReturnAsync(retry.Task); break;
                    }
                    continue;
                }
                if (await next is not { } read) break;
                next = null;
                using var attachment = read.Attachment;
                var message = read.Message.Message;
                if (read.Receipt == 0)
                {
                    if (message.Kind is Requested or Closed or Became && Observe(SessionFact.Read(message), read.Pos) is { } id)
                        await SettleAsync(id);
                }
                else if (!read.Request) await NoticeAsync(read);
                else
                {
                    try { await ServeAsync(read); }
                    catch (Exception error) when (error is JsonException or Refusal or OperationCanceledException)
                    {
                        await RefuseAsync(read, error.Message);
                    }
                }
            }
        }
        catch (ObjectDisposedException) { }
        finally
        {
            stopping.Cancel();
            try { await Task.WhenAll(pending); }
            catch (OperationCanceledException) { }
            catch (ObjectDisposedException) { }
            stopping.Dispose();
        }
    }

    sealed class Refusal(string reason) : Exception(reason);

    Task RefuseAsync(Read read, string reason) => writes.RetryAsync(() =>
        Handle.Acknowledge(read.Receipt, new(Refused, read.Message.Message.Subject) { Text = reason }));

    static void CheckWords(JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var field in value.EnumerateObject()) CheckWords(field.Value);
                break;
            case JsonValueKind.Array:
                if (value.GetArrayLength() == 0) throw new Refusal("Give at least one item.");
                foreach (var item in value.EnumerateArray()) CheckWords(item);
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
        var author = RuntimeService.From(read.Sender!);
        var seq = read.Message.Seq;
        var id = seq.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (name == "board")
        {
            var repository = Field("repository");
            await AnswerAsync(read, board.Roots.Where(t => t.Repository == repository).SelectMany(board.Tree));
            return;
        }
        Message change;
        if (name == "open") change = new(Opened, id) { Body = message.Body };
        else
        {
            var session = author.StartsWith(SessionPrefix, StringComparison.Ordinal) ? author[SessionPrefix.Length..] : null;
            var own = session is null ? null : Own(session, read.Pos);
            id = input.TryGetProperty("task", out _) ? Field("task") : own?.Task ?? throw new Refusal("Name a task.");
            var task = board.Find(id) ?? throw new Refusal($"No task {id}.");
            switch (name)
            {
                case "split" or "wait" when session is not null && (task.Holder is null || task.Holder != own?.Root):
                    throw new Refusal("Use your own live claim.");
                case "split" when task.Status is "ready" or "working":
                    await SplitAsync(read, task, input);
                    return;
                case "wait" when task.Status is "ready" or "working":
                    await WaitAsync(read, task, input);
                    return;
                case "stop" or "redirect":
                    if (author != Person) throw new Refusal("Only the person can steer a task.");
                    await SteerAsync(read, task, name, input);
                    return;
                case "note":
                    change = new(Noted, id) { Body = JsonSerializer.Serialize(new Note(author, Field("text")), Wire) };
                    break;
                case "status" when !input.TryGetProperty("status", out _):
                    await AnswerAsync(read, task);
                    return;
                case "status" when Field("status") == "abandoned" && task.Holder is null && task.Status is "ready" or "waiting" && session is null:
                    change = new(task.Copy is null ? Changed : Returning, id) { Body = "abandoned" };
                    break;
                case "status":
                    if (!task.WaitingFor.IsEmpty && Field("status") != "abandoned") throw new Refusal("The task is still waiting.");
                    if (task.Holder is null || session is not null && own?.Root != task.Holder)
                        throw new Refusal("Report progress on a live claim of your own.");
                    change = new(Changed, id) { Body = Field("status") };
                    break;
                case "claim" when task.Status == "ready" && !writers.ContainsKey(id):
                    await RecordAsync(new(Staffing, id) { Re = seq });
                    pending.Add(TakeAsync(task, AttemptName(task, seq), read));
                    return;
                default:
                    throw new Refusal($"Task {id} is already {task.Status}.");
            }
        }
        await AnswerAsync(read, board.After(change), change);
        if (change.Kind == Returning) await SettleAsync(id);
    }

    Task AnswerAsync(Read read, object result, params Message[] changes) =>
        CommitAsync([.. changes.Select(c => c with
        {
            Re = read.Message.Seq, Attrs = Attrs.None.With("author", RuntimeService.From(read.Sender!)),
        })], read, new(Done, read.Message.Message.Subject) { Text = JsonSerializer.Serialize(result, Wire) });

    Task RecordAsync(Message change) => CommitAsync([change]);

    // The last dependency, the wake and the message to the holder share one
    // commit. Recovery can never see a settlement with a wake still to send.
    async Task CommitAsync(Message[] changes, Read? read = null, Message? reply = null)
    {
        var messages = changes.SelectMany(Effects).ToArray();
        Task<Sent[]> SendAsync()
        {
            using var unit = Handle.BeginUnit();
            foreach (var message in messages) unit.Send(message);
            if (read is not null) unit.Acknowledge(read.Receipt, reply);
            return unit.CommitAsync();
        }
        Sent[] sent;
        do { sent = await writes.RetryAsync(SendAsync); }
        while (ReplaceDeniedWake(messages, sent));
        for (var i = 0; i < messages.Length; i++)
        {
            if (sent[i].Verdict is Verdict.Denied or Verdict.Unread)
                throw new Refusal(sent[i].Reason ?? $"Cannot send {messages[i].Kind}.");
            if (sent[i].Verdict == Verdict.Admitted && Member.Publications.Contains(messages[i].Kind))
                Fold(messages[i], sent[i].Seq);
        }
        // Withdrawal can undo the reply but cannot undo an accepted start.
        if (changes is [{ Kind: Claimed } claim] && sent[0].Verdict == Verdict.Undone) await RecordAsync(claim);
    }
}
