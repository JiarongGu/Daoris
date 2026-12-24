using System.Collections.Immutable;
using System.Text.Json;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Work;

/// <summary>What a colleague, a helper or an outside tool gave a task's writer, in its own words (note 121). <see cref="TaskAct"/> says what was done, for
/// whoever might do it again. This says what was learned, for whoever goes on with the task or checks its result. It is read from the act's own result on
/// the record, never from a writer's account of it.</summary>
public sealed record Evidence(string Session, ActId Act, string Input)
{
    /// <summary>The tool that was called. None where an agent was asked or started.</summary>
    internal string? Tool { get; init; }
    internal bool Helper { get; init; }
    /// <summary>The session started for it, and the role a colleague has.</summary>
    internal string? By { get; init; }
    internal string? Role { get; init; }
    /// <summary>The question's number, where someone already there took it: the answer comes in a fact of its own.</summary>
    internal long? Question { get; init; }
    /// <summary>The files a question went with, by the versions whoever answered it was told of (note 180).</summary>
    internal ImmutableArray<NamedFile> Along { get; init; } = [];
    internal IReadOnlyList<KeptFile>? Files { get; init; }
    /// <summary>What came back, or the beginning of it. None until something has.</summary>
    internal string? Text { get; init; }
    /// <summary>The entry of the session that holds all of it, where that is only the beginning.</summary>
    internal int? Whole { get; init; }
    string? Original => Whole is { } entry ? EntryOf(Session, entry) : null;
    // The address is told, never compared: the same long answer had twice is still one answer.
    string Given => Original is { } original ? $"{Text}{Cut(original)}" : Text!;
    internal bool Failed { get; init; }
    internal long At { get; init; }
    /// <summary>Someone has it, and no answer has come (note 118).</summary>
    internal bool Open => Text is null && (Question is not null || By is not null);

    // Characters of one answer, and of all a session is given: a long return cannot crowd out the request.
    const int Each = 4000, Most = 16_000;

    /// <summary>The start of the question or the brief, as one line.</summary>
    internal string Wants => JsonElement.Parse(Input).TryGetProperty(Helper ? "brief" : "text", out var words) ? TaskAct.Line(words.GetString()!, TaskAct.AskedMost) ?? "" : "";

    static Evidence? Of(SessionFact.ActIntended intent)
    {
        var asked = new Evidence(intent.Session, intent.Act, intent.Input);
        return intent.Door switch
        {
            AskDoor => asked,
            HelperDoor => asked with { Helper = true },
            { } door => TaskAct.Told(door) ? null : asked with { Tool = door },
            // A provider's own tools work on the folder or on the program itself, which is the writer's process. A connected server and the web are not.
            null => intent.About switch
            {
                { Does: Deed.Fetch or Deed.WebSearch } web => asked with { Tool = web.Tool ?? "web", Input = web.Subject ?? intent.Input },
                { Service: true, Tool: { } tool } served =>
                    asked with { Tool = tool, Input = served.Subject ?? intent.Input },
                _ => null,
            },
        };
    }

    // None where nothing came back: a refusal and a cut-off say nothing about the matter. A question someone had stays open.
    Evidence? With(SessionFact fact, long seq) => fact switch
    {
        SessionFact.ActEnded { End: ActEnd.Done, Question: { } question } sent => this with { Question = question, Along = [.. sent.With ?? []] },
        SessionFact.ActEnded { End: ActEnd.Done, Result: { Kind: Entry.Answer } answer } => Came(answer, seq),
        SessionFact.ActEnded { End: ActEnd.Done or ActEnd.Failed } ended when Tool is not null => Came(ended.Result, seq, ended.End == ActEnd.Failed),
        SessionFact.Answered { End: WorkAnswer } answered => Came(answered.Input, seq),
        _ => Open ? this : null,
    };

    Evidence? Came(Entry entry, long seq, bool failed = false)
    {
        // An answer's first line says which question or helper it is for.
        var text = (entry.Kind == Entry.Answer ? entry.Text[(entry.Text.IndexOf('\n') + 1)..] : entry.Text).Trim();
        var whole = text.Length <= Each && entry.Kept is null && entry.NotKept is null;
        return text.Length == 0 && entry.Files is not { Count: > 0 } ? null : this with { Text = text.Start(Each), Whole = whole ? null : entry.N, Failed = failed, At = seq, Files = entry.Files };
    }

    static string Cut(string address) => $"\n[cut: the rest is in {address}]";

    /// <summary>What a task has been given after this fact of a session working on it: the same list where the fact changes nothing.</summary>
    internal static ImmutableList<Evidence> Gather(ImmutableList<Evidence> given, SessionFact fact, long seq)
    {
        if (fact is SessionFact.ActIntended intent) return Of(intent) is { } asked ? given.Add(asked) : given;
        var index = fact switch
        {
            SessionFact.Requested { Parent: { } parent } => Find(parent.Session, parent.Act),
            SessionFact.ActEnded ended => Find(fact.Session, ended.Act),
            SessionFact.CutOff cut => Find(fact.Session, cut.Act),
            SessionFact.Answered answered => given.FindLastIndex(e => e.Session == fact.Session && e.Question == answered.Question),
            _ => -1,
        };
        if (index < 0) return given;
        var next = fact is SessionFact.Requested start ? given[index] with
            {
                By = start.Session, Role = start.Colleague ? start.Role : null,
                Along = [.. NamedFile.Read(start.Brief, start.Files).Files.Where(f => f.File is not null)],
            }
            : given[index].With(fact, seq);
        return next is null ? given.RemoveAt(index) : given.SetItem(index, next);

        int Find(string session, ActId act) => given.FindLastIndex(e => e.Act == act && e.Session == session);
    }

    /// <summary>What came back, oldest first, each under whoever gave it, or nothing where nothing did. The same answer had twice is told once. Where not all
    /// fits, agents come before tools and the newest before the older, and the account says how many it leaves out.</summary>
    internal static Statement[] Account(string opening, IEnumerable<Evidence> given, BoardItem task)
    {
        var came = given.Where(e => e.Text is not null).OrderByDescending(e => e.At)
            .DistinctBy(e => (e.Tool, e.Role, e.Helper, e.Input, e.Text,
                string.Join('\0', e.Along.Select(f => f.Content)), string.Join('\0', (e.Files ?? []).Select(f => f.Path)))).ToArray();
        var room = Most;
        var kept = came.OrderBy(e => e.Tool is not null).TakeWhile(e => (room -= e.Given.Length + e.Named.Length + Grounds.Handed(e.Files).Length) >= 0).OrderBy(e => e.At).ToArray();
        return came.Length == 0 ? []
            : [new($"\n\n{opening}{(kept.Length < came.Length ? $" {came.Length - kept.Length} more did not fit and are left out." : "")}"), .. kept.SelectMany(e => e.Told(task))];
    }

    string Named => Grounds.Listed("Given with it", Along.Select(f => (f.Sent, f.File!.Place)));

    IEnumerable<Statement> Told(BoardItem task)
    {
        var writer = SessionPrefix + Session;
        var text = (task.Direction is { } change && change.At > At ? Given + Grounds.Earlier : Given) + Grounds.Handed(Files);
        if (Tool is not null)
        {
            var with = TaskAct.Line(Input, TaskAct.AskedMost) is { } input and not "{}" ? $" with {input}" : "";
            yield return Grounds.Under($"{Tool}, called by {writer}{with}{(Failed ? ". It failed" : "")}", text, new("tool", Tool, writer) { Original = Original });
            yield break;
        }
        // What a writer told its own helper is its direction of its own work. What it asked someone else is what the answer answers.
        if (Helper)
        {
            yield return Grounds.Under($"{SessionPrefix}{By}, a helper {writer} started", text, new("answer", SessionPrefix + By, SessionPrefix + By) { Original = Original }, Files);
            yield break;
        }
        var question = JsonElement.Parse(Input);
        string? Asked(string field) => question.TryGetProperty(field, out var name) ? name.GetString() : null;
        var asked = By is not null ? $"{Role} ({SessionPrefix}{By})" : Asked("role")
            ?? (Asked("session") is var session && WorkProtocol.SessionOf(session!) is null ? SessionPrefix + session : session!);
        var words = Asked("text")!;
        yield return Grounds.Under($"{writer}, to {asked}", (words.Length > Each ? words.Start(Each) + Cut(writer) : words) + Named, new("question", writer, writer), [.. Along.Select(f => f.File!)]);
        yield return Grounds.Under(asked, text, new("answer", By is null ? asked : SessionPrefix + By, By is null ? writer : SessionPrefix + By) { Original = Original }, Files);
    }
}
