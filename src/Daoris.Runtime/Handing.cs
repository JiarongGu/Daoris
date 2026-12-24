using System.Collections.Immutable;
using System.Text;
using System.Text.Json;
using Daoris.Hal.Protocol;
using Daoris.Kernel;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Runtime;

/// <summary>What an agent has to hand on, each file under the name and version it knows it by, and how whoever is asked hears which one each is (note 180).
/// All of it follows from the record, so a file can be named however long ago it came and whatever is left of it in the window.</summary>
sealed class Handing
{
    const string AlongAttr = "along";
    // Enough to find a name again that was not written as it was given.
    const int Listed = 20;

    readonly Dictionary<string, NamedFile> names = new(StringComparer.Ordinal);
    readonly FileRevisions revisions = new();
    readonly List<string> labels = [];

    NamedFile Remember(NamedFile file)
    {
        var seen = file with { Revision = revisions.Number(file) };
        if (names.TryAdd(seen.Label, seen)) labels.Add(seen.Label);
        names[seen.Name] = names[seen.Label] = seen;
        if (seen.File is { } kept)
        {
            names[kept.Place] = seen;
            if (kept.Reading is { } text) names[KeptFile.PlaceOf(text)] = seen;
        }
        return seen;
    }

    internal int Next(string name) => revisions.Next(name);

    /// <summary>Every file the session was given. Waiting and withdrawn messages have not been read.</summary>
    internal static Handing Given(Session session) => Given(session, waiting: false);

    static Handing Given(Session session, bool waiting)
    {
        var held = new Handing();
        List<NamedFile> given = [];
        foreach (var entry in session.Entries.Where(e => e.Kind is Entry.Brief or Entry.Message or Entry.Question or Entry.Answer
            && (waiting || !session.Waiting.Contains(e.N)) && !session.TakenBack.Contains(e.N)))
        {
            var named = NamedFile.Read(entry.Text, entry.Files).Files;
            // A version the words tell belongs to that very file. The person's own came without one and takes what is left, also where it was read before.
            held.revisions.Reserve(entry.Text, named);
            given.AddRange(named.Select(file => file with { From = file.From ?? Giver(session, entry, file) }));
            // Files handed back may already appear by path in the words.
            if (entry.Files is not { Count: > 0 }) continue;
            var read = named.Select(f => f.File?.Path).ToHashSet(StringComparer.Ordinal);
            foreach (var file in entry.Files.Where(f => !read.Contains(f.Path)))
            {
                NamedFile other = new(file.Name, 1, "") { File = file };
                given.Add(other with { From = Giver(session, entry, other) });
            }
        }
        foreach (var file in given) held.Remember(file);
        return held;
    }

    // A file an agent gave is kept under the session it gave it from. Any other came from whoever said the words.
    static string? Giver(Session session, Entry entry, NamedFile file) =>
        file.File?.Path.Split('/') is [KeptFile.Results, var from, ..] ? SessionPrefix + from
        : entry.Kind == Entry.Brief ? session.From : entry.Author ?? entry.From;

    /// <summary>The file a name stands for: its latest version, an earlier one with its version beside the name, or the very one at a place.</summary>
    internal NamedFile? Find(string name) => names.GetValueOrDefault(name);

    internal string Known() => labels.Count == 0 ? ""
        : $" You were given: {string.Join("; ", labels.TakeLast(Listed))}{(labels.Count > Listed ? $"; and {labels.Count - Listed} before those" : "")}.";

    /// <summary>The files under the versions whoever is asked will know them by. What waits there and what is <paramref name="underway"/> to them counts too:
    /// they read it later, and by then each number has been told.</summary>
    internal static IReadOnlyList<NamedFile> For(Session? asked, IEnumerable<NamedFile> files, IEnumerable<NamedFile>? underway = null)
    {
        var known = asked is null ? new Handing() : Given(asked, waiting: true);
        foreach (var file in underway ?? []) known.revisions.Number(file);
        return [.. files.DistinctBy(f => (f.Name, f.Content)).Select(file => known.revisions.Number(file) is var version && version == file.Revision ? file
            : file with { Revision = version, Known = file.Revision })];
    }

    /// <summary>What goes with a question, on the runtime's answer to the one who asks it.</summary>
    internal static Attrs Write(IReadOnlyList<NamedFile> along) =>
        Attrs.None.With(AlongAttr, JsonSerializer.Serialize(along, SessionFact.Wire));

    internal static IReadOnlyList<NamedFile>? Read(Message? answer) =>
        answer?.Attrs[AlongAttr] is Value.Text { V: var along } ? JsonSerializer.Deserialize<NamedFile[]>(along, SessionFact.Wire) : null;

    /// <summary>The question as whoever has it reads it, with where each file is, and those files.</summary>
    internal static (string Words, IReadOnlyList<KeptFile>? Files) Told(string question, IReadOnlyList<NamedFile>? along) =>
        along is null ? (question, null) : (question + string.Concat(along.Select(f => f.Written())), [.. along.Select(f => f.File!)]);
}

public sealed partial class RuntimeService
{
    readonly Lock numbering = new();
    // Files numbered for someone at work whose question is not on the record yet, by the call that sends it.
    readonly Dictionary<(string Asker, long Call), (string To, IReadOnlyList<NamedFile> Files)> numbered = [];

    IReadOnlyList<NamedFile> Number(Message ask, string? to, bool atWork, NamedFile[] files)
    {
        lock (numbering)
        {
            var sessions = Table();
            foreach (var gone in numbered.Keys.Where(k => !sessions[k.Asker].PendingActs.Any(a => a.Seq == k.Call)).ToArray()) numbered.Remove(gone);
            var underway = !atWork ? [] : sessions.Values.SelectMany(s => s.Questions).Where(q => q.Value.Session == to).OrderBy(q => q.Key)
                .SelectMany(q => q.Value.With ?? []).Concat(numbered.Values.Where(n => n.To == to).SelectMany(n => n.Files));
            var along = Handing.For(to is null ? null : sessions.GetValueOrDefault(to), files, underway);
            if (atWork && ask.Re is { } call) numbered[(ask.Subject, call)] = (to!, along);
            return along;
        }
    }

    /// <summary>The files an agent hands on by these names, in their order: what it was given, else what its folder holds there, which is copied as it is now.
    /// A name that begins with ./ is always the one in the folder.</summary>
    async Task<NamedFile[]> NamedAsync(Stored request, Session session, IReadOnlyList<string> names, List<IDisposable> held, CancellationToken ct)
    {
        const string Here = "./";
        var given = Handing.Given(session);
        static string Within(string name) => (name.StartsWith(Here, StringComparison.Ordinal) ? name[Here.Length..] : name).TrimEnd('/');
        var found = names.Select(name => name.StartsWith(Here, StringComparison.Ordinal) ? null : given.Find(name)).ToArray();
        string[] own = [.. names.Where((_, i) => found[i] is null).Select(Within).Distinct(StringComparer.Ordinal)];
        ImmutableList<KeptFile> copied;
        try { copied = own.Length == 0 ? [] : await CopyAsync(request, session, own, folders: false, held, ct).ConfigureAwait(false); }
        catch (IOException fault) { throw new IOException(fault.Message + given.Known(), fault); }
        var local = copied.ToDictionary(file => file.Name, StringComparer.Ordinal);
        for (var i = 0; i < found.Length; i++)
        {
            if (found[i] is not { } file)
            {
                var name = Within(names[i]);
                found[i] = new(name, given.Next(name), "") { File = local[name], From = SessionPrefix + session.Id };
            }
            // It was given as words. Whoever is asked opens it as the file it was, and nobody reads it a second time in the conversation.
            else if (file.File is null)
            {
                var text = Encoding.UTF8.GetBytes(file.Text);
                var kept = await writes.RetryAsync(() => KeptFile.KeepAsync(new HalClient(handle), home, file.Name, text, writes.Deadline, ct), ct).ConfigureAwait(false);
                found[i] = file with { Text = "", File = kept };
            }
        }
        return found!;
    }
}
