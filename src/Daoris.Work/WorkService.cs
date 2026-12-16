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
    Attempt? interrupted;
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
                if (service.interrupted is { } attempt && read.Message.From == attempt.Sender) attempt.Request = message;
            }
            else if (Member.Publications.Contains(message.Kind))
            {
                if (message.Kind == Staffing) service.interrupted = new(service.board.Find(message.Subject)!, read.Message.From);
                if (message.Kind is Claimed or Released or Returning && service.interrupted?.Before.Id == message.Subject)
                    service.interrupted = null;
                service.Fold(message, read.Message.Seq);
            }
            else service.Observe(SessionFact.Read(message), read.Pos);
        }
        await service.writes.RetryAsync(() => handle.DeclareAndJoinAsync(Member.Name, Member.Served, 1, lease, until: until), until);
        return service;
    }

    // One reader orders claims and edits with the runtime's observations. Replay consumes
    // Work facts from the watch. Live writes fold at commit, before even an already queued call.
    public async Task RunAsync()
    {
        try
        {
            if (interrupted is { } attempt) await RecoverAsync(attempt);
            interrupted = null;
            foreach (var task in board.Latest) await SettleAsync(task.Id);
            while (await Handle.ReadAsync() is { } read)
            {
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
                    catch (Exception error) when (error is JsonException or CopyRefusedException or Refusal or OperationCanceledException)
                    {
                        await writes.RetryAsync(() => Handle.Acknowledge(read.Receipt, new(Refused, message.Subject) { Text = error.Message }));
                    }
                }
            }
        }
        catch (ObjectDisposedException) { }
    }

    sealed class Refusal(string reason) : Exception(reason);

    async Task ServeAsync(Read read)
    {
        var message = read.Message.Message;
        if (read.Group != Member.Name || !Member.Served.Contains(message.Kind))
            throw new Refusal("Send a Work door request as a broadcast.");
        var name = message.Kind[4..^2];
        var input = JsonElement.Parse(message.Body, new JsonDocumentOptions { AllowDuplicateProperties = false });
        Doors[name].ValidateInput(input);
        foreach (var field in input.EnumerateObject())
            if (string.IsNullOrWhiteSpace(field.Value.GetString())) throw new Refusal($"{field.Name} needs text.");
        string Field(string key) => input.GetProperty(key).GetString()!;
        var author = RuntimeService.From(read.Sender!);
        var seq = read.Message.Seq;
        var id = seq.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (name == "board")
        {
            var repository = Field("repository");
            await AnswerAsync(read, board.Latest.Where(t => t.Repository == repository));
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
                case "note":
                    change = new(Noted, id) { Body = JsonSerializer.Serialize(new Note(author, Field("text")), Wire) };
                    break;
                case "status" when !input.TryGetProperty("status", out _):
                    await AnswerAsync(read, task);
                    return;
                case "status" when Field("status") == "abandoned" && task.Status == "ready" && session is null:
                    change = new(task.Copy is null ? Changed : Returning, id) { Body = "abandoned" };
                    break;
                case "status":
                    if (task.Holder is null || session is not null && own?.Root != task.Holder)
                        throw new Refusal("Report progress on a live claim of your own.");
                    change = new(Changed, id) { Body = Field("status") };
                    break;
                case "claim" when task.Status == "ready" && !writers.ContainsKey(id):
                    change = new(Claimed, id) { Body = await StaffAsync(read, task) };
                    break;
                default:
                    throw new Refusal($"Task {id} is already {task.Status}.");
            }
        }
        change = change with { Re = seq, Attrs = Attrs.None.With("author", author) };
        await AnswerAsync(read, board.After(change), change);
        if (change.Kind == Returning) await SettleAsync(id);
    }

    async Task AnswerAsync(Read read, object result, Message? change = null)
    {
        var reply = new Message(Done, read.Message.Message.Subject) { Text = JsonSerializer.Serialize(result, Wire) };
        var sent = await writes.RetryAsync(async () =>
        {
            using var unit = Handle.BeginUnit();
            if (change is not null) unit.Send(change);
            unit.Acknowledge(read.Receipt, reply);
            return await unit.CommitAsync();
        });
        if (change is null) return;
        if (sent[0].Verdict == Verdict.Admitted) Fold(change, sent[0].Seq);
        else if (sent[0].Verdict == Verdict.Undone)
        {
            // Withdrawal can undo a reply but cannot undo a session that already started.
            if (change.Kind == Claimed) await RecordAsync(change);
        }
        else throw new InvalidOperationException(sent[0].Reason);
    }

    async Task RecordAsync(Message change)
    {
        var sent = await writes.RetryAsync(() => Handle.SendAdmittedAsync(change));
        Fold(change, sent.Seq);
    }
}
