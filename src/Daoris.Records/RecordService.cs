using System.Globalization;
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
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Cursor { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Limit { get; init; }
    /// <summary>The project of work with no repository. Left out, a person reads all such work, a session its own place's.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Workspace { get; init; }
    /// <summary>The project's own words, each of which an entry must carry: in its title, request, note, files or result.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? About { get; init; }

    [JsonIgnore] internal string[] Words => About?.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries) ?? [];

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
        return new(Word("repository") ?? "", Word("task"), from, until, Word("kind"))
        {
            Cursor = Word("cursor"), Workspace = Word("workspace"), About = Word("about"),
            Limit = !input.TryGetProperty("limit", out var size) ? null :
                size.TryGetInt32(out var limit) ? limit : throw new JsonException("Give a whole page size."),
        };
    }

    internal (long After, long Through) Range(long boundary)
    {
        if (Cursor is null) return (0, boundary);
        if (Cursor.Split('/') is [var left, var right] &&
            long.TryParse(left, NumberStyles.None, CultureInfo.InvariantCulture, out var after) &&
            long.TryParse(right, NumberStyles.None, CultureInfo.InvariantCulture, out var through) &&
            after >= 0 && after < through && through <= boundary) return (after, through);
        throw new JsonException("Give the cursor returned by record.");
    }

    public string ToBody() => JsonSerializer.Serialize(this, JsonSerializerOptions.Web);
}

/// <summary>The service owns selection and the request boundary. The publisher supplies
/// the public account of an event, including which questions it can answer.</summary>
public abstract record RecordEntry(long Seq, DateTimeOffset At, string Repository, string Task)
{
    /// <summary>The workspace the work is in, which keeps two projects without a repository apart.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Workspace { get; init; }

    public abstract bool Matches(string kind);

    /// <summary>Whether the entry carries the word, in any case: the publisher says which of its texts are the project's.</summary>
    public virtual bool Mentions(string word) => false;

    /// <summary>The seat and the cause of an entry that is a step-in, or null. The service counts these
    /// for the kind <c>stepIns</c> and never reads what the cause says.</summary>
    [JsonIgnore] public virtual (string Seat, string Cause)? Counted => null;
}

/// <summary>The count a page of step-ins carries: its own entries, by seat and by cause.</summary>
public sealed record StepInCounts(int Total, SortedDictionary<string, int> Seats, SortedDictionary<string, int> Causes)
{
    public const string Kind = "stepIns";

    public static StepInCounts Of(IEnumerable<RecordEntry> entries)
    {
        StepInCounts counts = new(0, [], []);
        var total = 0;
        foreach (var (seat, cause) in entries.Select(e => e.Counted).OfType<(string, string)>())
        {
            counts.Seats[seat] = counts.Seats.GetValueOrDefault(seat) + 1;
            counts.Causes[cause] = counts.Causes.GetValueOrDefault(cause) + 1;
            total++;
        }
        return counts with { Total = total };
    }
}

public sealed partial class RecordService
{
    static readonly JsonSerializerOptions Wire = new(JsonSerializerOptions.Web)
        { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };
    readonly RecordWrites writes;
    readonly Func<RecordQuery, Read, Task<string>> answer;

    RecordService(RecordWrites writes, Func<RecordQuery, Read, Task<string>> answer) =>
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
        Func<Func<Stored, T?>> projection, TimeSpan lease, TimeProvider clock, CancellationToken until)
        where T : RecordEntry
    {
        var writes = new RecordWrites(handle, clock, lease, TimeSpan.FromMilliseconds(100));
        await writes.RetryAsync(() => handle.DeclareAndJoinAsync(Member.Name, Member.Served, 1, lease, until: until), until);
        // One active fold, never a cached answer. An interleaved reader or a
        // restart can reconstruct the same state from the admitted prefix.
        (RecordQuery Next, Func<Stored, T?> Apply)? continuation = null;
        return new(writes, AnswerAsync);

        async Task<string> AnswerAsync(RecordQuery query, Read read)
        {
            var (after, through) = query.Range(read.Pos - 1);
            var resume = continuation?.Next == query;
            var apply = resume ? continuation!.Value.Apply : projection();
            continuation = null;
            var entries = new List<T>();
            var words = query.Words;
            var scoped = query.Workspace is not null || read.Sender!.Parent is not null;
            var now = clock.GetUtcNow();
            var renew = now + read.RenewAfter(now);
            // Bound both lock occupancy and the work between cursors, even
            // when the filter is sparse. Positions include private messages.
            var end = Math.Min(through, after + 2048);
            for (long start = resume ? after : 0; start < end;)
            {
                read.Ended.ThrowIfCancellationRequested();
                if (clock.GetUtcNow() >= renew)
                {
                    await writes.RetryAsync(() => handle.Renew(read.Receipt), read.Ended);
                    renew = clock.GetUtcNow() + lease / 2;
                }
                var stop = Math.Min(start + 128, end);
                foreach (var (pos, seq, kind) in store.Broadcasts(start, stop))
                {
                    read.Ended.ThrowIfCancellationRequested();
                    if (!kinds.Contains(kind)) continue;
                    var row = store.Get(seq)!;
                    // A claim or opening before the interval can determine a later result.
                    // A person's message names the session. Only the projection knows which task it held.
                    if (apply(row) is not { } entry || pos <= after || entry.Repository != query.Repository ||
                        scoped && query.Workspace != entry.Workspace || !words.All(entry.Mentions) ||
                        query.Task is not null && query.Task != entry.Task ||
                        entry.At < query.From || entry.At >= query.Until ||
                        query.Kind is not null && !entry.Matches(query.Kind)) continue;
                    entries.Add(entry);
                    if (entries.Count == (query.Limit ?? 64)) return Page(pos);
                }
                start = stop;
            }
            return Page(end);

            string Page(long position)
            {
                string? cursor = null;
                if (position < through)
                {
                    cursor = FormattableString.Invariant($"{position}/{through}");
                    continuation = (query with { Cursor = cursor }, apply);
                }
                // Even the first page needs an address at this boundary for a return visit.
                var start = FormattableString.Invariant($"{after}/{through}");
                var counts = query.Kind == StepInCounts.Kind ? StepInCounts.Of(entries) : null;
                return JsonSerializer.Serialize(new { entries, start, cursor, counts }, Wire);
            }
        }
    }

    static RecordQuery Within(Consumer sender, RecordQuery query)
    {
        if (sender.Parent is null) return query;
        if (sender.Attrs["place"] is not Value.Texts scopes) throw new JsonException("Missing project.");
        var place = Place.FromNames(scopes.V);
        var repository = place.Repository ?? "";
        if ((query.Repository.Length > 0 || query.Workspace is not null) && query.Repository != repository ||
            query.Workspace is not null && query.Workspace != place.Workspace)
            throw new JsonException("Read your own project's work.");
        return query with { Repository = repository, Workspace = place.Workspace };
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
                        var query = Within(read.Sender!, Parse(message.Body));
                        reply = new(Done, message.Subject) { Text = await answer(query, read) };
                    }
                    catch (OperationCanceledException) when (read.Ended.IsCancellationRequested) { }
                    catch (Exception e) when (e is JsonException or ArgumentException)
                    {
                        reply = new(Refused, message.Subject) { Text = e.Message };
                    }
                }
                await writes.RetryAsync(() => handle.Acknowledge(read.Receipt, read.Ended.IsCancellationRequested ? null : reply));
            }
        }
        catch (ObjectDisposedException) { }
    }
}
