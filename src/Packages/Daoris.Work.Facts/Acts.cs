using System.Collections.Immutable;
using System.Text;
using System.Text.Json;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Work;

/// <summary>What the record proves of an act. That it was meant to happen proves nothing: until it settles there is no more than the intent.</summary>
public enum Receipt { Open, Done, Failed, Unknown, Unstarted }

/// <summary>One act of a task's writers or their helpers that whoever goes on with the task has to know of, by the session it was done in. Its line
/// there holds the whole of it (note 104).</summary>
public sealed record TaskAct(string Session, ActId Act, string Does, string? Asked, DateTimeOffset At)
{
    /// <summary>Asked of a door. The rest the provider's program did itself.</summary>
    public bool Door { get; init; }
    public Receipt Receipt { get; init; }
    /// <summary>The start of what came back, or why nothing did.</summary>
    public string? Said { get; init; }
    /// <summary>The writer it was done for, where a helper did it.</summary>
    internal string Writer { get; init; } = Session;
    /// <summary>It changes files of the task's own folder and nothing else, which whoever opens the folder sees for itself.</summary>
    public bool Inside { get; internal init; }
    internal long Begun { get; init; }
    internal long Settled { get; init; }
    internal bool Unproven => Receipt is Receipt.Open or Receipt.Unknown;

    internal const int AskedMost = 200;
    const int SaidMost = 160;

    // Daoris's own doors leave their mark on the board itself, and a skill only gives its instructions. Going back to a source gives what is on the record already. Those of the record and of the repositories'
    // dependencies are named as their services do.
    static readonly HashSet<string> Own = [.. WorkProtocol.Doors, "record", "read_dependencies", "refresh_dependencies", "correct_dependency",
        HandBackDoor, AskDoor, HelperDoor, HandOverDoor, SourceDoor];

    /// <summary>A door whose use the board tells already, or that only gives instructions.</summary>
    internal static bool Told(string door) => Own.Contains(door) || door.Split('.') is ["plugin", _, "skill", _, ..];

    /// <summary>The act as it is begun, or none where it changes nothing or the board tells it already.</summary>
    internal static TaskAct? Of(SessionFact.ActIntended intent, string writer, long seq, DateTimeOffset at)
    {
        if (intent.Door is { } door)
            return Told(door) ? null
                : new(intent.Session, intent.Act, door, Line(intent.Input, AskedMost), at) { Door = true, Writer = writer, Begun = seq };
        if (Reads(intent.Class, intent.About)) return null;
        var files = intent.Files ?? [];
        // A connected tool has no verb of its own, so its name says what was done.
        return new(intent.Session, intent.Act, intent.About is { Does: Deed.Other, Tool: { } tool } ? tool
                : JsonNamingPolicy.CamelCase.ConvertName((intent.About?.Does is { } does and not Deed.Other ? does : Usual(intent.Class)).ToString()),
            Line(intent.About?.Subject ?? files.FirstOrDefault()?.Path ?? intent.Input, AskedMost), at)
        {
            Writer = writer, Begun = seq,
            Inside = intent.About?.Does is Deed.Write or Deed.Edit or Deed.Delete or Deed.Move && files.Count > 0
                && files.All(f => !Path.IsPathRooted(f.Path) && (f.To is null || !Path.IsPathRooted(f.To))),
        };
    }

    /// <summary>The act with what the record says became of it, or none where whoever goes on need not know of it any more.</summary>
    internal TaskAct? With(SessionFact fact, long seq) => fact switch
    {
        SessionFact.CutOff { Unstarted: true } => this with { Receipt = Receipt.Unstarted, Settled = seq },
        SessionFact.CutOff cut => this with
        {
            Receipt = Receipt.Unknown, Settled = seq,
            Said = cut.Why is { } why ? Line(why, SaidMost) : null,
        },
        // A provider may only know at the end that a command read and changed nothing.
        SessionFact.ActEnded ended when Inside || !Door && ended.About is { } about && Reads(ActClass.Other, about) => null,
        SessionFact.ActEnded ended => this with
        {
            Receipt = ended.End switch { ActEnd.Done => Receipt.Done, ActEnd.Failed => Receipt.Failed, _ => Receipt.Unstarted },
            Said = Line(ended.Result.Text, SaidMost), Settled = seq,
        },
        _ => this,
    };

    static bool Reads(ActClass of, ActAbout? about) => of is ActClass.Read or ActClass.Fetch or ActClass.Helper
        || about?.Does is Deed.Read or Deed.List or Deed.Search or Deed.Fetch or Deed.WebSearch or Deed.Delegate or Deed.Plan;

    static Deed Usual(ActClass of) => of switch { ActClass.Write => Deed.Write, ActClass.Run => Deed.Run, _ => Deed.Other };

    // The start of a text as one line.
    internal static string? Line(string text, int most)
    {
        var line = new StringBuilder();
        foreach (var c in text.AsSpan().Trim())
        {
            if (line.Length >= most) return line.ToString().Start(most) + "…";
            if (!char.IsWhiteSpace(c)) line.Append(c);
            else if (line[^1] != ' ') line.Append(' ');
        }
        return line.Length == 0 ? null : line.ToString();
    }

    // Unknown first: those are what a writer must not take for either. What Daoris carried out for it comes before what the program ran itself.
    static readonly (string Heading, Func<TaskAct, bool> Of)[] Groups =
    [
        ("Result unknown. Each may already have taken effect. Check the result before repeating it.",
            a => a.Unproven),
        ("Failed. A part of each may be done.", a => a.Receipt == Receipt.Failed),
        ("Carried out. Only the latest commands are shown.", a => a.Receipt == Receipt.Done),
        ("Refused, or cut off before it was let begin. Nothing of these happened.", a => a.Receipt == Receipt.Unstarted),
    ];

    // Characters of one group: the newest that fit, so a long history cannot crowd out the request.
    const int Most = 2400;

    /// <summary>The account of these acts whoever goes on is given, each with the task it was done for where that is another.</summary>
    internal static string? Account(IEnumerable<(BoardItem Task, TaskAct Act)> acts, string task)
    {
        var text = new StringBuilder();
        foreach (var group in acts.ToLookup(a => Array.FindIndex(Groups, g => g.Of(a.Act))).OrderBy(g => g.Key))
        {
            text.Append(text.Length == 0 ? "" : "\n\n").Append(Groups[group.Key].Heading);
            var room = Most;
            foreach (var (from, act) in group.OrderByDescending(a => a.Act.Door).ThenByDescending(a => a.Act.Begun))
            {
                var line = $"\n- {act.Does}{(act.Asked is null ? "" : $" {act.Asked}")} ({SessionPrefix}{act.Session}{(from.Id == task ? "" : $", for task {from.Id}")})"
                    + (act.Receipt == Receipt.Open ? ": no result on the record yet" : act.Said is null ? "" : $": {act.Said}");
                if ((room -= line.Length) < 0)
                {
                    text.Append("\n- [older ones left out]");
                    break;
                }
                text.Append(line);
            }
        }
        return text.Length == 0 ? null : text.ToString();
    }
}

public sealed partial class Board
{
    /// <summary>What was done for a task: by its own writers, and for the parts that came back to it without an answer, which nobody has told it of.</summary>
    internal IEnumerable<(BoardItem Task, TaskAct Act)> Unaccounted(BoardItem task) =>
        Did(Unheard(task));

    /// <summary>The task and the parts whose work no answer has told it of.</summary>
    internal IEnumerable<BoardItem> Unheard(BoardItem task) => Walk(task, part => part.Settled && (part.Parent != task.Id || !part.Answered));

    /// <summary>What was done for a part that came back without an answer.</summary>
    internal IEnumerable<(BoardItem Task, TaskAct Act)> LeftBy(BoardItem part) => Did(Walk(part, p => p.Settled));

    static IEnumerable<(BoardItem Task, TaskAct Act)> Did(IEnumerable<BoardItem> tasks) => tasks.SelectMany(t => t.Acts, (t, act) => (t, act));

    // The writer each session acts for, a helper's the one that started it, and that writer's task. A door can answer after its session closed.
    readonly Dictionary<string, (string Task, string Writer)> working = [];

    // Of what the programs ran themselves and saw end, the latest for each task. What a door did, and what has no known result, stays.
    const int Ran = 40;

    // What the writers of a task and their helpers did, and what they were given (Evidence), for whoever goes on with it. It is read from the same facts
    // as the session's own lines and changes nothing else about the task. Gives the task where this altered what was done.
    Step Do(SessionFact fact, Stored row)
    {
        if (fact is SessionFact.Requested start)
        {
            if (start.Parent is { } parent)
            {
                if (!working.TryGetValue(parent.Session, out var home)) return default;
                working[start.Session] = home;
                items[home.Task] = items[home.Task] with { Evidence = Evidence.Gather(items[home.Task].Evidence, start, row.Seq) };
            }
            else if (start is { ReadOnly: false, Task: { } id } && items.ContainsKey(id)) working[start.Session] = (id, start.Session);
            return default;
        }
        if (!working.TryGetValue(fact.Session, out var at)) return default;
        var (before, task) = (items[at.Task], items[at.Task]);
        if (Evidence.Gather(task.Evidence, fact, row.Seq) is var given && given != task.Evidence) items[task.Id] = task = task with { Evidence = given };
        var act = fact switch
        {
            SessionFact.ActIntended begun => begun.Act,
            SessionFact.ActEnded ended => ended.Act,
            SessionFact.CutOff cut => cut.Act,
            _ => null,
        };
        if (act is null) return default;
        var acts = task.Acts;
        if (fact is SessionFact.ActIntended intent)
        {
            if (TaskAct.Of(intent, at.Writer, row.Seq, row.At) is not { } known) return default;
            acts = acts.Add(known);
        }
        else
        {
            var index = acts.FindLastIndex(a => a.Act == act && a.Session == fact.Session);
            if (index < 0) return default;
            acts = acts[index].With(fact, row.Seq) is { } settled ? acts.SetItem(index, settled) : acts.RemoveAt(index);
            if (acts.Count(a => a is { Door: false, Unproven: false }) > Ran) acts = acts.RemoveAt(acts.FindIndex(a => a is { Door: false, Unproven: false }));
        }
        touched.Add(task.Id);
        return new(before, items[task.Id] = task with { Acts = acts });
    }
}
