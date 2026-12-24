using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Daoris.Configuration;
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
    /// <summary>One room of the workspace. Left out, the whole workspace is read, its rooms with it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Room { get; init; }
    /// <summary>One session: what the person said there, the work done or handed out there and the lessons recorded from it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Session { get; init; }
    /// <summary>The project's own words, each of which an entry must carry: in its title, request, note, files or result.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? About { get; init; }

    /// <summary>One lesson, by the id of any version of it: every version, each with what was said around the words it came from.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Lesson { get; init; }

    /// <summary>It asks for lessons, so what whoever asks learned for themselves elsewhere belongs to it.</summary>
    [JsonIgnore] internal bool Learned => Lesson is not null || Kind == "lessons";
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
            Cursor = Word("cursor"), Workspace = Word("workspace"), Room = Word("room"), Session = Word("session"), About = Word("about"),
            Lesson = Word("lesson"),
            Limit = !input.TryGetProperty("limit", out var size) ? null :
                size.TryGetInt32(out var limit) ? limit : throw new JsonException("Give a whole page size."),
        };
    }

    /// <summary>The boundary the first page of a reading fixed, and the newest position this page may show. Each page goes further back.</summary>
    internal (long Through, long From) Range(long boundary)
    {
        if (Cursor is null) return (boundary, boundary);
        if (Cursor.Split('/') is [var left, var right] &&
            long.TryParse(left, NumberStyles.None, CultureInfo.InvariantCulture, out var through) &&
            long.TryParse(right, NumberStyles.None, CultureInfo.InvariantCulture, out var from) &&
            from <= through && through <= boundary) return (through, from);
        throw new JsonException("Give the cursor returned by record, or none to read from the newest.");
    }

    /// <summary>The query as a call writes it. Work with no repository names none.</summary>
    public string ToBody()
    {
        var body = JsonSerializer.SerializeToNode(this, JsonSerializerOptions.Web)!.AsObject();
        if (Repository.Length == 0) body.Remove("repository");
        return body.ToJsonString();
    }
}

/// <summary>The service owns selection and the request boundary. The publisher supplies
/// the public account of an event, including which questions it can answer.</summary>
public abstract record RecordEntry(long Seq, DateTimeOffset At, string Repository, string Task)
{
    /// <summary>The workspace the work is in, which keeps two projects without a repository apart.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Workspace { get; init; }
    /// <summary>The room of the workspace the work is in.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Room { get; init; }

    public abstract bool Matches(string kind);

    /// <summary>Whether the entry is of the session: its publisher says what came about there.</summary>
    public virtual bool In(string session) => false;

    /// <summary>Whose the entry is, for whoever works in the session: their own, which goes with them from one place to the next, somebody else's own, or
    /// nobody's in particular.</summary>
    public virtual bool? Own(string session) => null;

    /// <summary>Whether the entry is a version of the lesson of this id.</summary>
    public virtual bool IsOf(string lesson) => false;

    /// <summary>The entry with all there is to read back of it, for whoever asks for this one alone.</summary>
    public virtual RecordEntry InFull() => this;

    /// <summary>Whether the entry carries the word, in any case: the publisher says which of its texts are the project's.</summary>
    public virtual bool Mentions(string word) => false;

    /// <summary>The entry as whoever asks is shown it, and as it stands now, or null where it is not theirs to see. A session opened to check a piece
    /// of work carries that work's id in <paramref name="reads"/>. The publisher decides what of it such a reader is shown.</summary>
    public virtual RecordEntry? For(string? reads) => this;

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

    public static Door Door => field ??= SettingsFile.ReadDoors(typeof(RecordService), new(Member))[Name];

    public static RecordQuery Parse(string body)
    {
        var input = JsonElement.Parse(body, new JsonDocumentOptions { AllowDuplicateProperties = false });
        Door.ValidateInput(input);
        return RecordQuery.Read(input);
    }

    /// <summary><paramref name="projection"/> folds the whole record in admission order, one fact at a time, into the entries its publisher makes public.</summary>
    public static async Task<RecordService> OpenAsync<T>(Handle handle, IStore store, IReadOnlySet<string> kinds,
        Func<Stored, T?> projection, TimeSpan lease, TimeProvider clock, CancellationToken until)
        where T : RecordEntry
    {
        var writes = new RecordWrites(handle, clock, lease, TimeSpan.FromMilliseconds(100));
        await writes.RetryAsync(() => handle.DeclareAndJoinAsync(Member.Name, Member.Served, 1, lease, until: until), until);
        // The public entries by read position. An entry can depend on anything before it, so the record is folded once from its beginning, and
        // each question takes up only what was admitted since the last. A restart folds it again.
        List<(long Pos, RecordEntry Entry)> entries = [];
        long folded = 0;
        return new(writes, AnswerAsync);

        async Task<string> AnswerAsync(RecordQuery query, Read read)
        {
            var (through, from) = query.Range(read.Pos - 1);
            await FoldAsync(read);
            var reads = (read.Sender!.Attrs[Reads] as Value.Text)?.V;
            var words = query.Words;
            var scoped = query.Workspace is not null || read.Sender!.Parent is not null;
            // One lesson is the person's to read wherever it was learned. An agent reads those of its place and its own wherever it is, and nobody else's own.
            var asks = read.Sender!.Parent is null ? null : (read.Sender!.Attrs["session"] as Value.Text)?.V ?? "";
            bool Theirs(RecordEntry entry) => query.Learned && (asks is null ? query.Lesson is not null : entry.Own(asks) == true);
            bool Here(RecordEntry entry) => entry.Repository == query.Repository && (!scoped || query.Workspace == entry.Workspace) && (query.Room is null || query.Room == entry.Room);
            RecordEntry? Shown(RecordEntry entry) => (Here(entry) && (asks is null || entry.Own(asks) != false) || Theirs(entry)) && (query.Lesson is null || entry.IsOf(query.Lesson))
                && (query.Task is null || query.Task == entry.Task) && (query.Session is null || entry.In(query.Session)) && !(entry.At < query.From) && !(entry.At >= query.Until)
                && entry.For(reads) is { } shown && (query.Kind is null || shown.Matches(query.Kind)) && words.All(shown.Mentions)
                // A reader judges by the guidance itself. What an agent said on the way to it stays out of the reading.
                ? query.Lesson is null || reads is not null ? shown : shown.InFull() : null;
            var (page, limit) = (new List<(long Pos, RecordEntry Entry)>(), query.Limit ?? 64);
            string? cursor = null;
            // From the newest back, so what was decided last is read first. One match beyond the page tells that there is another.
            for (var i = entries.FindLastIndex(e => e.Pos <= from); i >= 0; i--)
            {
                read.Ended.ThrowIfCancellationRequested();
                if (Shown(entries[i].Entry) is not { } shown) continue;
                if (page.Count == limit)
                {
                    cursor = FormattableString.Invariant($"{through}/{entries[i].Pos}");
                    break;
                }
                page.Add((entries[i].Pos, shown));
            }
            // Even the first page needs an address at this boundary for a return visit.
            var start = FormattableString.Invariant($"{through}/{from}");
            var counts = query.Kind == StepInCounts.Kind ? StepInCounts.Of(page.Select(e => e.Entry)) : null;
            // As objects, each is written as its publisher declares it. A role's own copy of the door may describe another order, so the page says its own.
            return JsonSerializer.Serialize(new { order = "newestFirst", entries = page.Select(e => (object)e.Entry), start, cursor, counts, reads }, Wire);
        }

        async Task FoldAsync(Read read)
        {
            var now = clock.GetUtcNow();
            var renew = now + read.RenewAfter(now);
            while (folded < read.Pos - 1)
            {
                if (clock.GetUtcNow() >= renew)
                {
                    await writes.RetryAsync(() => handle.Renew(read.Receipt), read.Ended);
                    renew = clock.GetUtcNow() + lease / 2;
                }
                // Bound how long each read holds the record. A withdrawn question leaves what it folded to the next one.
                var stop = Math.Min(folded + 128, read.Pos - 1);
                foreach (var (pos, seq, kind) in store.Broadcasts(folded, stop))
                {
                    read.Ended.ThrowIfCancellationRequested();
                    if (kinds.Contains(kind) && projection(store.Get(seq)!) is { } entry) entries.Add((pos, entry));
                    folded = pos;
                }
                read.Ended.ThrowIfCancellationRequested();
                folded = stop;
            }
        }
    }

    // Set on a session's consumer by Configuration from what Work opened the session with.
    const string Reads = "reads";

    static RecordQuery Within(Consumer sender, RecordQuery query)
    {
        if (sender.Parent is null)
            return query.Room is null || query.Workspace is not null ? query : throw new JsonException($"Name the workspace that room {query.Room} is in.");
        if (sender.Attrs["place"] is not Value.Texts scopes) throw new JsonException("Missing project.");
        var place = Place.FromNames(scopes.V);
        var repository = place.Repository ?? "";
        if ((query.Repository.Length > 0 || query.Workspace is not null) && query.Repository != repository ||
            query.Workspace is not null && query.Workspace != place.Workspace || query.Room is not null && place.Repository is not null)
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
