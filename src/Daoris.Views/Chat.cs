using Daoris.Runtime;
using Daoris.Runtime.Protocol;

namespace Daoris.Views;

/// <summary>One of several in a chat with the person (note 152), as the chat's own row tells of them: whose session it is, how it stands, and what it can
/// be asked. The row's own state speaks for them all.</summary>
public sealed record ChatSeat(string Row, string Role)
{
    public string? Companion { get; init; }
    /// <summary>What the settings called the companion when they joined. None before their session first opened.</summary>
    public string? Named { get; init; }
    /// <summary>The maker and model that ran, as on any conversation.</summary>
    public string? Who { get; init; }
    public SessionSection? Section { get; init; }
    public Signal? Signal { get; init; }
    public Words? Detail { get; init; }
    public string? Why { get; init; }
    public DateTimeOffset? Until { get; init; }
    /// <summary>Since when it is doing what it does.</summary>
    public DateTimeOffset At { get; init; }
    public IReadOnlyList<string> Acts { get; init; } = [];

    internal static ChatSeat Of(Row row, Session session) => new(row.Id, session.Role)
    {
        Companion = session.Companion, Named = session.Named, Who = row.Who, Section = row.Section, Signal = row.Signal, Detail = row.Detail,
        Why = row.Evidence.Why, Until = row.Until, At = row.At, Acts = row.Acts,
    };
}

/// <summary>The lines a conversation's place shows: those of its session, or of every session of a chat woven into one. Each session's own lines keep their
/// order. What the person said stands where they said it and once, however many it was for.</summary>
sealed class Chat(string id)
{
    readonly List<(string Id, SessionRows Rows)> members = [];
    // The position the second one joined at. From there on a line also says whose it is.
    long joined;

    public string Id => id;

    public void Add(string session, SessionRows rows, long since)
    {
        members.Add((session, rows));
        if (members.Count == 2) joined = since;
    }

    readonly record struct Line(long Key, int Member, int At, string Id);

    static bool Said(Row row) => row is { Voice: Voice.Person, Evidence.Entry.Kind: Entry.Brief or Entry.Message };

    // Every copy of the words the person gave to several at once. The first on record stands for them.
    Dictionary<long, List<(int Member, int At, Row Row)>> Shared()
    {
        Dictionary<long, List<(int, int, Row)>> shared = [];
        foreach (var (at, member) in members.Index())
            foreach (var (n, line) in member.Rows.Lines().Index())
                if (member.Rows[line] is var row && Said(row) && row.Evidence.Entry!.Round is { } round)
                {
                    if (!shared.TryGetValue(round, out var copies)) shared[round] = copies = [];
                    copies.Add((at, n, row));
                }
        return shared;
    }

    static (int Member, int At, Row Row) First(List<(int Member, int At, Row Row)> copies) => copies.MinBy(c => c.Row.First);

    List<Line> Weave(Dictionary<long, List<(int Member, int At, Row Row)>> shared)
    {
        List<Line> lines = [];
        foreach (var (at, member) in members.Index())
        {
            // A line that settled late, such as the end of a turn, stays behind the ones it followed.
            var key = 0L;
            foreach (var (n, line) in member.Rows.Lines().Index())
            {
                var row = member.Rows[line];
                if (members.Count > 1 && Said(row))
                {
                    if (row.Evidence.Entry!.Round is null) lines.Add(new(row.First, at, n, line));
                    continue;
                }
                key = Math.Max(key, row.First);
                lines.Add(new(key, at, n, line));
            }
        }
        if (members.Count == 1) return lines;
        lines.AddRange(shared.Values.Select(First).Select(c => new Line(c.Row.First, c.Member, c.At, c.Row.Id)));
        return [.. lines.OrderBy(l => l.Key).ThenBy(l => l.Member).ThenBy(l => l.At)];
    }

    string Place(int member) => $"session/{members[member].Id}";

    // Whose line it is, and what it has to do with the others' lines.
    Row Told(Row row, int member, Dictionary<long, List<(int Member, int At, Row Row)>> shared)
    {
        if (members.Count == 1) return row;
        var version = Math.Max(row.Version, joined);
        if (!Said(row))
        {
            var asked = members[member].Rows.Asked(row.Id);
            var answers = asked is not null && members[member].Rows.Find(asked)?.Evidence.Entry?.Round is { } to && shared.TryGetValue(to, out var words) ? First(words).Row.Id : asked;
            return row with { Seat = Place(member), Replies = answers, Version = version };
        }
        if (row.Evidence.Entry!.Round is not { } round) return row with { To = [Place(member)], Version = version };
        var copies = shared[round];
        // It has been taken up once one of them has it. How each of them stands is on the chat's own row.
        var taken = copies.Find(c => c.Row.State?.Key is not ("status.queued" or "status.offered")).Row ?? row;
        return row with { To = [.. copies.Select(c => Place(c.Member))], State = taken.State, Version = Math.Max(version, copies.Max(c => c.Row.Version)) };
    }

    IEnumerable<(Row Row, bool Line)> All(IEnumerable<Line> lines, Dictionary<long, List<(int, int, Row)>> shared) =>
        lines.SelectMany(l => members[l.Member].Rows.All([l.Id]).Select(r => r.Line ? (Told(r.Row, l.Member, shared), true) : r));

    /// <summary>The latest lines, reaching back at least to an anchor on one of them or under it, each followed by what it holds.
    /// Asked is the request the part left out was working on.</summary>
    public (int Earlier, string? Asked, IEnumerable<(Row Row, bool Line)> Rows) Read(int tail, string? anchor)
    {
        var shared = Shared();
        var lines = Weave(shared);
        var from = anchor is null ? -1 : lines.FindIndex(Holds(anchor, shared));
        var skip = Math.Max(0, lines.Count - (from < 0 ? tail : Math.Max(tail, lines.Count - from)));
        var asked = lines.Take(skip).Select(l => members[l.Member].Rows[l.Id]).LastOrDefault(Found.Asks);
        return (skip, Passage.OneLine(asked?.Text), All(lines.Skip(skip), shared));
    }

    // The line a row is on, also where the row is the copy of the person's words that another one stands for.
    Predicate<Line> Holds(string row, Dictionary<long, List<(int Member, int At, Row Row)>> shared)
    {
        var line = members.Select(m => m.Rows.Holder(row)).OfType<string>().FirstOrDefault() ?? row;
        if (shared.Values.FirstOrDefault(copies => copies.Exists(c => c.Row.Id == line)) is { } copies) line = First(copies).Row.Id;
        return l => l.Id == line;
    }

    /// <summary>Every line with the act it stands for, taken by reference so a search can walk them outside the watch.</summary>
    public (Row Line, Act? Act)[] Everything()
    {
        var shared = Shared();
        return [.. All(Weave(shared), shared).Select(r => (r.Row, members.Select(m => m.Rows.ActOn(r.Row.Id)).FirstOrDefault(a => a is not null)))];
    }

    public ActDetail? Detail(string row) => members.Select(m => m.Rows.Detail(row)).FirstOrDefault(d => d is not null);

    public IReadOnlyList<PaneMaterial> Materials() => members.Count == 1 ? members[0].Rows.Materials()
        : [.. members.SelectMany(m => m.Rows.Materials()).OrderBy(m => m.At).DistinctBy(m => (m.Name, m.Text, m.File?.Path))];

    /// <summary>What each of them made. They work in one folder, so what one made is there for all.</summary>
    public IReadOnlyList<(string Row, SessionOutputs Outputs)> Outputs => [.. members.Select(m => ($"session/{m.Id}", m.Rows.Outputs))];

    /// <summary>Every move from one model to the next, each under its own session.</summary>
    public IReadOnlyList<Relayed> Relays => [.. members.SelectMany(m => m.Rows.Relays)];

    /// <summary>The line where the agents' side begins that this person has not read to the end of. It holds still while they read.</summary>
    public string? Unread { get; set; }

    public void Visit(EntryNavigation place)
    {
        Unread = null;
        if (place is not { Seen: > 0, Unread: true }) return;
        var lines = Weave(Shared());
        var at = lines.FindIndex(l => members[l.Member].Rows[l.Id] is var row && row.First > place.Seen && row.Voice != Voice.Person);
        if (at > 0) Unread = lines[at].Id;
    }
}
