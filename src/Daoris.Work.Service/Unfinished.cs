using System.Text.Json;
using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Runtime;
using static Daoris.Runtime.Protocol.RuntimeProtocol;
using static Daoris.Work.WorkProtocol;

namespace Daoris.Work;

// Somebody new where work was left (note 226): what there is, and going on with one of them.
public sealed partial class WorkService
{
    // An agent the person talks with directly can be given what there is, and reads it first. A writer has its own work, a part only its lead's words, and an
    // independent reader judges by its request alone, so none of them is shown any of it.
    bool Near(BoardItem task, Conversation? talk) => talk is not null && Here(task, talk.Place, talk.Folder);

    /// <summary>Whether a task belongs where an agent stands: in the same repository, or without one in the same workspace. Where neither side names a workspace the folder
    /// decides, the person's own that both work in. An agent in no folder of the person's is at the general entry, where all that has no project is.</summary>
    bool Here(BoardItem task, Place place, string? folder) => place.Repository is { } repository ? task.Repository == repository
        : task.Plain && ((place.Workspace ?? task.Workspace) is not null ? task.Workspace == place.Workspace : folder is null || Shares(task, folder));

    // The window and the runtime spell one folder with either separator.
    bool Shares(BoardItem task, string? folder)
    {
        static string Spelled(string path) => path.Replace('\\', '/').TrimEnd('/');
        return folder is not null && task.InPlace && folders.Equals(Spelled(task.Folder), Spelled(folder));
    }

    const int Listing = 24;

    /// <summary>What is not finished where the sender works, in words, from the one after <paramref name="after"/> on. It gives nobody anything to do.</summary>
    string Unfinished(Conversation talk, Consumer? to, string? after)
    {
        var all = board.All.Where(t => Near(t, talk)).Where(t => t is { Settled: false, ReturnTo: null, Dropped: false, Retrospective: null })
            .OrderBy(t => t.Holder is not null).ThenByDescending(t => t.Version).ToArray();
        if (all.Length == 0) return "Nothing is unfinished here.";
        // The one the last page ended with can be finished by now. Starting again shows a few twice and leaves none out.
        var from = after is null ? 0 : Array.FindIndex(all, t => t.Id == after) + 1;
        var (page, left) = (all.Skip(from).Take(Listing).ToArray(), all.Length - from - Listing);
        return (from > 0 ? $"Not finished here, after task {after}:\n" : (after is null ? "" : $"Task {after} is not among them any more, so this is from the start. ") + "Not finished here, what nobody is at first:\n")
            + (page.Length == 0 ? "(nothing more)" : string.Join("\n", page.Select(t => Told(t, to, talk.Folder))))
            + (left > 0 ? $"\n({left} more: status with unfinished true and after \"{page[^1].Id}\")" : "")
            + "\n\nThis is only to know. None of it is yours unless the person wants you to go on with it. status with its task shows all there is of one, and reassign with that task"
            + " takes it on as it stands. Do not begin the same work anew.";
    }

    string Told(BoardItem task, Consumer? to, string? folder)
    {
        // How its session stands. Whom Work reminds of it is another matter.
        var now = task.Holder is { } writer ? At(writer) : null;
        // Only what keeps it from going on now: the start that is refused, or the last word on how it came to stand. A stop or a hand-over since then is that word, and
        // one that was handed back is on its way again.
        var why = (task switch
        {
            { Status: "staffing" } => task.Failing?.Reason,
            { Holder: null, Status: "ready" or "person" } => task.Notes.FirstOrDefault(n => n.LetsGo || n.Action is Freed or Unstaffed && n.Author == Author) is { LetsGo: false } last ? last.Text : null,
            _ => null,
        })?.Split('\n')[0];
        var state = task switch
        {
            { Paused: true } => "held by the person until resumed",
            { Holder: { } holder } => $"{SessionPrefix}{holder} has it" + (now?.Is == Stand.Person ? " and waits for the person" : now?.Stalled == true ? " and gives no sign of life" : ""),
            { WaitingFor.IsEmpty: false } => $"waits for task {string.Join(", ", task.WaitingFor)}",
            { Status: "person" } => "came back and waits for the person",
            { Status: "readyToLand" } => "checked, and waits to land",
            { Status: "checking" } => "somebody else is reading or checking what was handed back",
            { Status: "staffing" } => "about to start",
            _ => "nobody has it",
        };
        var made = task.Latest is { } latest ? $" Version {latest.Number} is there" + (latest.Verdict == "fix" ? ", and its reader asked for changes." : ".") : "";
        return $"- Task {task.Id} ({task.Title}), {task.DisplayState}: {state}{(why is { Length: > 0 } ? $" ({why})" : "")}. It was given to {Grounds.To(task)}"
            + (task.InPlace && !Shares(task, folder) ? $" in the folder {task.Folder}" : "")
            + (task.Companion is { } id && Mate.Called(to, id) is { } name ? $" ({name})" : "") + $", for {Owed(task)}.{made}";
    }

    static string Owed(BoardItem task) => task.Parent is { } lead ? $"task {lead}" : task.Conversation is { } conversation ? SessionPrefix + conversation
        : task.From is Person or null ? "the person" : task.From;

    // The person can answer a card long after it was put, and the work can have gone to somebody meanwhile, by another card or by hand. An agent asked for it as it
    // stood then, so its request ends there and nobody who has just begun is let go for it.
    static bool GoneSince(BoardItem task, long asked) => task.Claim > asked || task.Notes.Any(n => n.To is not null && n.At > asked);

    async Task ReassignAsync(Read read, BoardItem task, JsonElement input, string author, Conversation? talk, bool lead, bool holds)
    {
        if (author != Person && !holds && !lead && !Near(task, talk)) throw new Refusal("Only the person, the current writer, its lead or an agent in conversation with the person here can pass on this work.");
        if (holds && task.LettingGo) throw new Refusal("You are already being relieved. The stop or handover stands.", "changed");
        if (author != Person && GoneSince(task, read.Message.Seq)) throw new Refusal($"Task {task.Id} went to somebody after you asked for it: {Grounds.To(task)}. Nothing was changed. "
            + "Tell the person, and look at it again before you ask anew.", "changed");
        // Only a newcomer takes work for itself. A writer and its lead name the next hands.
        var changes = team.Reassign(task, input, author, Services.Seat(read), lead || talk is null ? null : new(talk.Role, talk.Companion), lead, Delegates(read));
        if (talk is null || lead) await AnswerAsync(read, task.Id, changes);
        else await AnswerAsync(read, then =>
        {
            // The old holder and draft are still on the board until release. Returning them here invited a second attempt in the chat's own folder.
            var work = then[task.Id];
            return new { work.Id, work.Role, work.Companion, next = "Assigned. Daoris continues this task in a separate session with its files and draft. "
                + "The result goes to the original requester. Tell the person it is assigned. Do not look for files, redo the work or hand it back in this chat." };
        }, changes);
    }
}
