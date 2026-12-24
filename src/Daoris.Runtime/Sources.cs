using System.Globalization;
using System.Text.Json;
using Daoris.Configuration;
using Daoris.Hal.Protocol;
using Daoris.Kernel;
using Daoris.Passages;
using Daoris.Runtime.Protocol;

namespace Daoris.Runtime;

/// <summary>Going back to an original (note 177). A session is given the beginning of something long and the address of all of it. With read_source its agent
/// takes the lines it needs from there, and no more. It opens what the session has itself, and what its brief gives it on the record. An address that only
/// stands in somebody's words opens nothing.</summary>
static class Sources
{
    internal const string Door = RuntimeProtocol.SourceDoor;

    // An answer stays below what an entry holds whole (Policy.WholeResult), its numbers and marks counted, so it is never itself cut.
    internal const int Lines = 200, MostLines = 400;
    const int Hits = 40, Most = 12 << 10;

    internal sealed record Wanted(string Source, string? Find, long? Line, int Lines, long? At);

    /// <summary>Where all of it is: an entry that holds it, or a file kept under Daoris's home, by its content's name where the record has one.</summary>
    internal sealed record Location(string Address, string? Text, string? Path = null, string? Blob = null, string? NotKept = null);

    internal static Wanted Read(JsonElement given)
    {
        string? Word(string name) => given.TryGetProperty(name, out var value) ? value.GetString() : null;
        long? Number(string name) => !given.TryGetProperty(name, out var value) ? null
            : value.TryGetInt64(out var number) ? number : throw new JsonException($"{name} takes a whole number");
        // An address is often copied with the mark it stood under.
        var source = Word("source")!.Trim();
        if (source.StartsWith('[')) source = source[(source.IndexOf(']') + 1)..].Trim();
        var wanted = new Wanted(source, Word("find"), Number("line"), (int)Math.Min(Number("lines") ?? Lines, MostLines), Number("at"));
        if (wanted.Source.Length == 0) throw new JsonException("source says what to read: the address you were given");
        if (wanted.Find is { } words && (words.Length == 0 || words.Contains('\n'))) throw new JsonException("find takes words that stand in one line");
        if (wanted.At is not null && (wanted.Find ?? (object?)wanted.Line) is not null) throw new JsonException("at goes on inside a line. Leave line and find out with it");
        return wanted;
    }

    /// <summary>What a run is given: the door only where the session has something to go back to.</summary>
    internal static Given Offering(Session s, Given given) =>
        s.Sources.Any(source => source.Original is not null)
        || s.Entries.Any(e => e.Kept is not null || e.Reference is not null || e.Files is { } files && files.Any(f => f.Reading is not null || f.Type is null))
            ? given : given with { Doors = given.Doors.Remove(Door) };

    /// <summary>What an address leads to for this session, none where it was given nothing there.</summary>
    internal static Location? Find(Session s, string address, Func<string, Session?> session)
    {
        if (Numbered(address) is { } number) return Entry(s, number, address);
        if (address.StartsWith(RuntimeProtocol.SessionPrefix, StringComparison.Ordinal))
            return s.Sources.Any(source => source.Original == address)
                && address[RuntimeProtocol.SessionPrefix.Length..].Split('/') is [var id, var entry] && session(id) is { } there && Numbered(entry) is { } at
                ? Entry(there, at, address) : null;
        const string placed = $"{KeptFile.Placed}/";
        var path = address.StartsWith(placed, StringComparison.Ordinal) ? address[placed.Length..] : address;
        foreach (var entry in s.Entries)
        {
            if (!Given(s, entry)) continue;
            if (entry.Kept == path) return new(path, null, path, entry.Blob);
            if (entry.Whole is { Text: { } result } held && held.Path == path) return new(path, result, NotKept: entry.NotKept);
            if (entry.Call?.Whole is { Text: { } input } call && call.Path == path) return new(path, input);
            if (entry.Files?.Any(f => f.Path == path || f.Reading == path) == true) return new(path, null, path);
        }
        return null;
    }

    static int? Numbered(string text) => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : null;

    // What waits for a turn is not said yet, and what was taken back never was.
    static bool Given(Session s, Entry entry) => !s.Waiting.Contains(entry.N) && !s.TakenBack.Contains(entry.N);

    static Location? Entry(Session s, int number, string address)
    {
        var entry = s.Entries.Find(e => e.N == number);
        if (entry?.Reference is { } whole) entry = s.Entries.Find(e => e.N == whole);
        return entry is null || !Given(s, entry) ? null : new(address, entry.Text, entry.Kept, entry.Blob, entry.NotKept);
    }

    /// <summary>The lines asked for, under what they are part of, or why there are none.</summary>
    internal static async Task<(string? Text, string? Why)> PartAsync(SourceText text, Wanted wanted, string address, CancellationToken ct)
    {
        if (!text.IsText) return (null, $"{address} is not text. Open it with a tool of your own where you have the file.");
        if (text.Lines == 0) return (null, $"{address} is empty.");
        var line = wanted.Line ?? 1;
        if (line > text.Lines) return (null, $"{address} has {text.Lines} lines.");
        if (wanted.Find is { } words)
        {
            var found = await text.FindAsync(words, line, Hits, Most, ct).ConfigureAwait(false);
            var from = line > 1 ? $" from line {line}" : "";
            return found.Lines.Count == 0 ? ($"[{address}: no line{from} of {text.Lines} has it]", null)
                : ($"[{address}: the lines{from} of {text.Lines} that have it]\n{found.Numbered()}", null);
        }
        var part = await (wanted.At is { } at ? text.OnAsync(at, wanted.Lines, Most, ct) : text.LinesAsync(line, wanted.Lines, Most, ct)).ConfigureAwait(false);
        return part is null ? (null, wanted.At is null ? $"{address} could not be read there." : $"{address} ends before that.")
            : ($"[{address}: lines {part.Line} to {part.Last} of {text.Lines}]\n{part.Numbered()}", null);
    }
}

public sealed partial class RuntimeService
{
    readonly SourceFiles sources;

    async Task<Message> SourceAsync(Stored request, Session session, CancellationToken ct)
    {
        var m = request.Message;
        var wanted = Sources.Read(JsonElement.Parse(m.Body));
        if (Sources.Find(session, wanted.Source, Table().GetValueOrDefault) is not { } original)
            return Refusal(m, $"you were given nothing at {wanted.Source}. Name it as you were given it: the address beside a cut, the entry number or the path of a file you were given.");
        try
        {
            var (text, why) = original.Path is { } path ? await FileAsync(path).ConfigureAwait(false)
                : await Sources.PartAsync(SourceText.Of(original.Text!), wanted, original.Address, ct).ConfigureAwait(false);
            // Only the beginning was ever kept of this one, and whoever reads it has to know.
            if (text is not null && original.NotKept is { } lost) text += $"\n[not kept: there is no more of it, {lost}]";
            return text is null ? Refusal(m, why!) : new(RuntimeProtocol.Done, m.Subject) { Text = text };
        }
        catch (Exception fault) when (fault is HalFault or IOException) { return Refusal(m, $"{original.Address} could not be read: {fault.Message}"); }

        async Task<(string? Text, string? Why)> FileAsync(string path)
        {
            var (place, name) = (path[..path.IndexOf('/')], path[(path.IndexOf('/') + 1)..]);
            // The runtime holds the results' folder itself. What was given lies in another.
            using var other = place == Results ? null
                : (await writes.RetryAsync(() => new HalClient(handle).OpenLeaseAsync($"{home}/{place}", writes.Deadline, cancel: ct), ct).ConfigureAwait(false)).Required();
            var files = other ?? results;
            if (await files.StatAsync(name).ConfigureAwait(false) is not { Folder: false, Link: false } entry) return (null, $"{path} is no longer there.");
            if (await sources.OpenAsync(files, name, entry, original.Blob, ct).ConfigureAwait(false) is not { } file) return (null, Changed(path));
            if (original.Blob is { } blob && file.Id != blob) return (null, $"{path} no longer holds what was kept there.");
            var part = await Sources.PartAsync(file, wanted, path, ct).ConfigureAwait(false);
            return await file.HoldsAsync(ct).ConfigureAwait(false) ? part : (null, Changed(path));
        }

        static string Changed(string path) => $"{path} changed while it was read.";
    }
}
