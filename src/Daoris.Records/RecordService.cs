using System.Text.Json;
using System.Text.Json.Serialization;
using Daoris.Configuration;
using Daoris.Hal.Protocol;
using Daoris.Kernel;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Records;

public sealed record RecordQuery(string Repository,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Task,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? From,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? Until,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Kind)
{
    public static RecordQuery Read(JsonElement input)
    {
        string? Word(string field)
        {
            if (!input.TryGetProperty(field, out var value)) return null;
            var word = value.GetString();
            return !string.IsNullOrWhiteSpace(word) ? word : throw new JsonException($"Give a nonblank {field}.");
        }
        DateTimeOffset? Time(string field)
        {
            if (!input.TryGetProperty(field, out var value)) return null;
            if (value.TryGetDateTimeOffset(out var time) && value.GetString() is { Length: > 10 } text
                && text.AsSpan(11).ContainsAny('Z', '+', '-')) return time;
            throw new JsonException($"Give {field} as an absolute time with an offset.");
        }
        var from = Time("from");
        var until = Time("until");
        if (from >= until) throw new JsonException("The start must precede the end.");
        return new(Word("repository")!, Word("task"), from, until, Word("kind"));
    }

    public string ToBody() => JsonSerializer.Serialize(this, JsonSerializerOptions.Web);
}

/// <summary>The service owns selection and the request boundary. The publisher supplies
/// the public account of an event, including which questions it can answer.</summary>
public abstract record RecordEntry(long Seq, DateTimeOffset At, string Repository, string Task)
{
    public abstract bool Matches(string kind);
}

public sealed partial class RecordService
{
    static readonly JsonSerializerOptions Wire = new(JsonSerializerOptions.Web)
        { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };
    readonly RecordWrites writes;
    readonly Func<RecordQuery, long, CancellationToken, string> answer;

    RecordService(RecordWrites writes, Func<RecordQuery, long, CancellationToken, string> answer) =>
        (this.writes, this.answer) = (writes, answer);

    public static Door Door => field ??= Declaration();
    static Door Declaration()
    {
        using var reader = new StreamReader(typeof(RecordService).Assembly.GetManifestResourceStream("Daoris.Records.Doors.json")!);
        return SettingsFile.Read(new(Member), reader.ReadToEnd(), Scope.Machine).Doors[Name];
    }

    public static RecordQuery Parse(string body)
    {
        var input = JsonElement.Parse(body, new JsonDocumentOptions { AllowDuplicateProperties = false });
        Door.ValidateInput(input);
        return RecordQuery.Read(input);
    }

    public static async Task<RecordService> OpenAsync<T>(Handle handle, IStore store, IReadOnlySet<string> kinds,
        Func<IEnumerable<Stored>, IEnumerable<T>> project, TimeSpan lease, TimeProvider clock, CancellationToken until)
        where T : RecordEntry
    {
        var writes = new RecordWrites(handle, clock, lease, TimeSpan.FromMilliseconds(100));
        await writes.RetryAsync(() => handle.DeclareAndJoinAsync(Member.Name, Member.Served, 1, lease, until: until), until);
        return new(writes, Answer);

        string Answer(RecordQuery query, long through, CancellationToken ended)
        {
            IEnumerable<Stored> Facts()
            {
                if (query.Task is { } task)
                {
                    foreach (var (_, row) in store.Broadcasts(task, "", through))
                    {
                        ended.ThrowIfCancellationRequested();
                        if (kinds.Contains(row.Message.Kind)) yield return row;
                    }
                }
                else foreach (var (_, seq, kind) in store.Broadcasts(0, through))
                {
                    ended.ThrowIfCancellationRequested();
                    if (kinds.Contains(kind)) yield return store.Get(seq)!;
                }
            }
            // Fold before filtering by time. The opening or a claim can precede the interval.
            return JsonSerializer.Serialize(project(Facts()).Where(e => e.Repository == query.Repository
                && !(e.At < query.From || e.At >= query.Until)
                && (query.Kind is null || e.Matches(query.Kind))), Wire);
        }
    }

    public async Task RunAsync()
    {
        var handle = writes.Handle;
        try
        {
            while (await handle.ReadAsync() is { } read)
            {
                using var attachment = read.Attachment;
                var message = read.Message.Message;
                Message? reply = null;
                if (read.Request)
                {
                    try
                    {
                        if (read.Group != Member.Name) throw new JsonException("Broadcast a record request.");
                        var query = Parse(message.Body);
                        if (read.Sender!.Parent is not null && (read.Sender.Attrs["place"] is not Value.Texts scopes
                            || !scopes.V.Contains(Scope.Repository(query.Repository).Name)))
                            throw new JsonException("Read the record of your own repository.");
                        reply = new(Done, message.Subject) { Text = answer(query, read.Pos - 1, read.Ended) };
                    }
                    catch (OperationCanceledException) when (read.Ended.IsCancellationRequested) { continue; }
                    catch (Exception e) when (e is JsonException or ArgumentException)
                    {
                        reply = new(Refused, message.Subject) { Text = e.Message };
                    }
                }
                await writes.RetryAsync(() => handle.Acknowledge(read.Receipt, reply));
            }
        }
        catch (ObjectDisposedException) { }
    }
}
