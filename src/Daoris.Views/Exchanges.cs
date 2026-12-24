using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using F = Daoris.Runtime.SessionFact;

namespace Daoris.Views;

/// <summary>Where a file on the exchange card opens and, when known, the revision its recipient saw.</summary>
public sealed record Enclosure(string Name, string Path, int? Revision = null);

/// <summary>One time a session turned to another and waits for what comes back (note 169): a question, or a part of its work given to a helper. Its row says
/// in Text what it was about, in Detail and Signal how it stands, and in Latest what came of it.</summary>
public sealed record Exchange(string By)
{
    /// <summary>Whose it is: the one started for it, the one asked by name, or whoever took it. None while nobody has.</summary>
    public string? To { get; init; }
    /// <summary>The role that was asked, and the companion meant in it.</summary>
    public string? Role { get; init; }
    public string? Companion { get; init; }
    /// <summary>A helper on part of the work, under the asker's own role.</summary>
    public bool Help { get; init; }
    /// <summary>The line it was asked on, the line it came in as where it was taken, and the line that brought the answer back.</summary>
    public string? Line { get; init; }
    public string? Entry { get; init; }
    public string? Reply { get; init; }
    /// <summary>What its asker had in hand and asked it for.</summary>
    public string? In { get; init; }
    /// <summary>The first one between the same two, which this goes on from.</summary>
    public string? After { get; init; }
    /// <summary>Just what travelled with this question and this reply. A later answer can carry a new file under the same name.</summary>
    public IReadOnlyList<Enclosure>? Sent { get; init; }
    public IReadOnlyList<Enclosure>? Returned { get; init; }
}

/// <summary>Reads them off the conversations' own facts. The one that asks and the one that answers each record only their own side, so this joins the two
/// for whoever follows it from either.</summary>
sealed class Exchanges(IReadOnlyDictionary<string, SessionHeader> sessions)
{
    sealed class Turn(string id, string by, string line, string text, long seq, DateTimeOffset since)
    {
        public string Id => Row(id);
        public string By => by;
        public string Line => line;
        public string Text => text;
        public long Seq => seq;
        public DateTimeOffset Since => since;
        public string? To, Named, Role, Companion, Entry, Reply, Latest;
        public DateTimeOffset? Deadline, Ended;
        public IReadOnlyList<Enclosure>? Sent, Returned;
        // Someone has it. One asked by name can still be busy with something else.
        public bool Help, Taken, Spoken, Well;
        public Words? Outcome;
        public Turn? In, After;
        public readonly List<Turn> Within = [];
    }

    readonly Dictionary<string, Turn> turns = [];
    readonly Dictionary<string, Turn> lines = [];
    readonly Dictionary<string, List<Turn>> from = [], to = [];
    readonly List<(long Seq, Turn Turn)> sent = [];

    /// <summary>Its row, by the question's number or the session that was started for it.</summary>
    public static string Row(string key) => $"exchange/{key}";

    // An answer stands whole on the line that brought it. Here is enough of it to read without going there.
    const int Most = 4000;

    static List<Turn> At(Dictionary<string, List<Turn>> lists, string session) => lists.TryGetValue(session, out var list) ? list : lists[session] = [];

    static string Act(string session, ActId act) => $"session/{session}/act/{act.Run}/{act.Turn}/{act.Id}";

    // What a session is on for somebody else.
    Turn? InHand(string session) => to.GetValueOrDefault(session)?.FindLast(t => t is { Taken: true, Outcome: null });

    void Open(string key, Turn turn, string? whom, string? origin = null)
    {
        turn.In = InHand(turn.By);
        turns[key] = lines[turn.Line] = turn;
        At(from, turn.By).Add(turn);
        turn.In?.Within.Add(turn);
        if (whom is not null) Reaches(turn, whom, origin);
    }

    // It goes on from what the two already had, wherever that was asked.
    void Reaches(Turn turn, string whom, string? origin = null)
    {
        if (turn.To == whom) return;
        if (turn.To is { } former) At(to, former).Remove(turn);
        (turn.After ?? turn.In)?.Within.Remove(turn);
        // A finished colleague continues in a new session. Only its recorded origin ties those two answers together.
        var earlier = from[turn.By].TakeWhile(t => t != turn).FirstOrDefault(t => t.To == (origin ?? whom) && t.In == turn.In);
        turn.After = earlier?.After ?? earlier;
        (turn.After ?? turn.In)?.Within.Add(turn);
        turn.To = whom;
        At(to, whom).Add(turn);
    }

    static void Settle(Turn turn, string outcome, bool well, string? latest, DateTimeOffset at) =>
        (turn.Outcome, turn.Well, turn.Latest, turn.Ended) = (new($"views.exchange.{outcome}"), well,
            latest?.Trim() is not { Length: > 0 } text ? null : text.Length > Most ? Passage.Head(text, Most) + "…" : text, at);

    static Enclosure[]? Enclosed(IReadOnlyList<KeptFile>? files, IReadOnlyList<NamedFile>? batch = null) =>
        files?.Select((file, i) => new Enclosure(file.Name, file.Path, batch?[i].Revision)).ToArray();

    // The first line says whose answer it is, for the agent that reads it.
    static string Said(Entry answer) => answer.Text.IndexOf('\n') is >= 0 and var first ? answer.Text[(first + 1)..] : answer.Text;

    /// <summary>True where it changed one of them. The session's own header has the fact already.</summary>
    public bool Observe(Observation read)
    {
        var (fact, _, seq, _, at) = read;
        var id = fact.Session;
        switch (fact)
        {
            case F.Requested { Parent: { } parent, ReadOnly: false } start when parent.Session != id:
                var (brief, batch) = NamedFile.Separate(start.Brief, start.Files);
                Open(id, new(id, parent.Session, Act(parent.Session, parent.Act), brief, seq, at)
                    { Help = !start.Colleague, Role = start.Colleague ? start.Role : null, Companion = start.Companion, Sent = Enclosed(start.Files, batch), Taken = true }, id, start.Origin?.Session);
                return true;
            case F.ActEnded { Question: { } key } asks when sessions[id].Current.Questions.TryGetValue(key, out var question):
                Open($"{key}", new($"{key}", id, Act(id, asks.Act), question.Text, seq, at)
                    { Named = question.Session, Role = question.Role, Companion = question.Companion, Deadline = question.Deadline,
                        Sent = asks.With?.Select(file => new Enclosure(file.Name, file.File!.Path, file.Revision)).ToArray() }, question.Session);
                return true;
            case F.QuestionSent asked when turns.TryGetValue($"{asked.Question}", out var turn):
                sent.Add((seq, turn));
                return false;
            // The question and the message that carries it are one commit, so the last one sent before the message is the one it carries.
            case F.Entered { Entry: { Kind: Entry.Question } words, Work: { } work }:
                var (askedText, materials) = NamedFile.Separate(words.Text, words.Files);
                if (sent.FindLast(s => s.Seq < work.Seq).Turn is not { Outcome: null } taken || taken.By == id || taken.Text != askedText) return false;
                Reaches(taken, id);
                taken.Sent ??= Enclosed(words.Files, materials);
                (taken.Taken, taken.Spoken, taken.Entry) = (true, false, $"session/{id}/entry/{words.N}");
                return true;
            case F.Entered { Entry: { Kind: Entry.Brief or Entry.Message } words } when turns.TryGetValue(id, out var own) && own.Entry is null:
                own.Sent ??= Enclosed(words.Files);
                own.Entry = $"session/{id}/entry/{words.N}";
                return true;
            case F.Entered { Entry: { Kind: Entry.Said } words } when !string.IsNullOrWhiteSpace(words.Text) && InHand(id) is { } speaking:
                speaking.Spoken = true;
                return false;
            case F.Answered answer when turns.TryGetValue($"{answer.Question}", out var turn) && turn.Outcome is null:
                turn.Returned = Enclosed(answer.Input.Files);
                turn.Reply = $"session/{id}/entry/{answer.Input.N}";
                if (answer.End == RuntimeProtocol.WorkAnswer)
                {
                    var answered = turn.Spoken || turn.Returned is { Count: > 0 };
                    Settle(turn, answered ? "answered" : "silent", answered, answered ? Said(answer.Input) : null, at);
                }
                else if (answer.End == Kernel.Kinds.TimedOut) Settle(turn, "late", false, null, at);
                else if (answer.End == Kernel.Kinds.Interrupted) Settle(turn, "gone", false, null, at);
                else Settle(turn, "failed", false, Said(answer.Input), at);
                return true;
            case F.ActEnded { HandedBack: true } when InHand(id) is { } speaking:
                speaking.Spoken = true;
                return false;
            case F.ActEnded { Result: { Kind: Entry.Answer } words } back when lines.TryGetValue(Act(id, back.Act), out var turn) && turn is { Outcome: null, To: { } whose }:
                turn.Returned = Enclosed(words.Files);
                turn.Reply = $"session/{id}/entry/{words.N}";
                var close = sessions[whose].Row.Evidence.Close;
                if (close?.Failed is { } why) Settle(turn, "failed", false, why, at);
                else if (turn.Returned is not { Count: > 0 } && string.IsNullOrWhiteSpace(close?.Result ?? Said(words))) Settle(turn, "silent", false, null, at);
                else Settle(turn, turn.Help ? "returned" : "answered", true, close?.Result ?? Said(words), at);
                return true;
            case F.CutOff cut when lines.TryGetValue(Act(id, cut.Act), out var turn) && turn.Outcome is null:
                Settle(turn, "gone", false, null, at);
                return true;
            // Whoever stopped gives the question back, for another to take.
            case F.Became { State: SessionState.Stopped } when InHand(id) is { } left && left.Id != Row(id):
                (left.Taken, left.Entry) = (false, null);
                if (left.Named is null)
                {
                    At(to, id).Remove(left);
                    left.To = null;
                }
                return true;
            // Nobody is left to hear the answer.
            case F.Closed when from.GetValueOrDefault(id)?.FindAll(t => t.Outcome is null) is { Count: > 0 } open:
                foreach (var turn in open) Settle(turn, "dropped", true, null, at);
                return true;
            default:
                return false;
        }
    }

    /// <summary>The answer this fact brought back to whoever asked, in its own words. None where nobody answered: what the runtime says of that is for the
    /// agent.</summary>
    public Entry? Answer(SessionFact fact) => fact switch
    {
        F.Answered answer when turns.GetValueOrDefault($"{answer.Question}") is { Well: true, Latest: { } words } => answer.Input with { Text = words },
        F.ActEnded { Result: { Kind: Entry.Answer } back } end when lines.GetValueOrDefault(Act(end.Session, end.Act)) is { Well: true, Latest: { } words } => back with { Text = words },
        _ => null,
    };

    readonly record struct Standing(Words Words, Signal Signal, SessionSection Section, DateTimeOffset? Until = null, DateTimeOffset? Quiet = null);

    Standing Stand(Turn turn)
    {
        if (turn.Outcome is { } outcome) return new(outcome, !turn.Well ? Signal.Fail : turn.Reply is null ? Signal.Rest : Signal.Ok, SessionSection.Earlier);
        if (!turn.Taken) return new(new(turn.Named is null ? "views.exchange.open" : "views.exchange.busy"), Signal.Rest, SessionSection.Active, turn.Deadline);
        var row = sessions[turn.To!].Own;
        if (row.Section == SessionSection.NeedsYou) return new(row.Detail!, Signal.You, SessionSection.NeedsYou, row.Until);
        // Whoever down the line waits for the person speaks for the one above, as a part does for its request.
        foreach (var inner in turn.Within)
            if (inner.Outcome is null && Stand(inner) is { Section: SessionSection.NeedsYou } waiting) return waiting;
        return new(row.Detail!, row.Signal ?? Signal.Rest, SessionSection.Active, row.Until, row.Quiet);
    }

    /// <summary>Those the sessions asked, those that came to the ones shown, and all that came of each, in the order they were asked.</summary>
    public IReadOnlyList<Row> Around(IEnumerable<string> asking, IEnumerable<string> shown, Func<string, Row?> held, Func<string, long> next)
    {
        HashSet<Turn> found = [];
        void Take(Turn turn)
        {
            if (found.Add(turn)) turn.Within.ForEach(Take);
        }
        foreach (var session in asking) from.GetValueOrDefault(session)?.ForEach(Take);
        foreach (var session in shown) to.GetValueOrDefault(session)?.ForEach(Take);
        return [.. found.OrderBy(t => t.Seq).Select(t => Told(t, held(t.Id), next))];
    }

    static string? Place(string? session) => session is null ? null : $"session/{session}";

    Row Told(Turn turn, Row? held, Func<string, long> next)
    {
        var stand = Stand(turn);
        var exchange = new Exchange($"session/{turn.By}")
        {
            To = Place(turn.To), Role = turn.Role, Companion = turn.Companion, Help = turn.Help, Line = turn.Line, Entry = turn.Entry, Reply = turn.Reply,
            In = turn.In?.Id, After = turn.After?.Id, Sent = turn.Sent, Returned = turn.Returned,
        };
        if (held is not null && held.Exchange == exchange && held.Signal == stand.Signal && held.Section == stand.Section && held.Until == stand.Until &&
            held.Quiet == stand.Quiet && held.Ended == turn.Ended && held.Latest == turn.Latest && stand.Words.Same(held.Detail) &&
            held.Children.SequenceEqual(turn.Within.Select(t => t.Id))) return held;
        return new(turn.Id, "exchange", next(turn.Id), new(turn.Help ? "views.exchange.help" : "views.exchange"), turn.Since, turn.Ended ?? turn.Since, new(0))
        {
            Exchange = exchange, Text = Passage.OneLine(turn.Text), Latest = turn.Latest, Detail = stand.Words, Signal = stand.Signal, Section = stand.Section,
            Until = stand.Until, Quiet = stand.Quiet, Ended = turn.Ended, Children = [.. turn.Within.Select(t => t.Id)],
        };
    }
}
