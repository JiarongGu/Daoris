using System.Globalization;
using System.Text.Json;
using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Runtime;
using static Daoris.Runtime.Protocol.RuntimeProtocol;
using static Daoris.Work.Team;
using static Daoris.Work.WorkProtocol;

namespace Daoris.Work;

// Learning is one door for the person and for agents given it by their role: a lesson names where it came from, who gave it,
// why, for whom and whether the person said it, and changes only by a later lesson that replaces or withdraws it, whoever
// recorded the version in effect, so every version stays on record. A note stays a word on one task.
public sealed partial class WorkService
{
    // What a lesson is recorded from: the place it holds for, the role whose practice it can be, the companion at work there, and
    // what the person said there. Heard is the session whose lines a quotation is found among.
    sealed record Origin(string Task, string? Session, string? Workspace, string Repository, string Role, string? Companion, string? Heard, Func<string, bool> Said);

    // Every line said, with whose it is, for what a lesson quotes (note 153).
    readonly Lines lines = new();

    Task LearnAsync(Read read, BoardItem task, JsonElement input, string author, string? session)
    {
        // A reader or helper has no task of its own to learn from; the writer holding it does.
        if (session is not null && task.Holder != session) throw new Refusal("Learn only from work you hold.");
        // A replacement can already be named while the old writer is still speaking.
        var writer = session is null ? null : families.GetValueOrDefault(session)?.Writer;
        return LearnAsync(read, new Origin(task.Id, null, task.Workspace, task.Repository, writer?.Role ?? task.Role,
            writer is null ? task.Companion : writer.Companion, task.Holder ?? task.LastSession, text => Board.PersonSaid(task, text)), input, author);
    }

    Task LearnAsync(Read read, Conversation from, JsonElement input, string author) => LearnAsync(read,
        new Origin("", from.Session, from.Place.Workspace, from.Place.Repository ?? "", from.Role, from.Companion, from.Session, text => PersonSaid(from.Session, text)), input, author);

    // The conversation a lesson comes from where no task is meant: the one named, or the agent's own.
    Conversation? Conversing(JsonElement input, string? session)
    {
        if (!input.TryGetProperty("session", out var named))
            return session is null || input.TryGetProperty("task", out _) ? null : conversations.GetValueOrDefault(session);
        if (input.TryGetProperty("task", out _)) throw new Refusal("Name the task or the conversation it comes from, not both.");
        var id = named.GetString()!;
        if (session is not null && id != session) throw new Refusal("Learn only from your own conversation.");
        return conversations.GetValueOrDefault(id) ?? throw new Refusal($"{id} is no conversation opened directly. Name the task it works on.");
    }

    async Task LearnAsync(Read read, Origin from, JsonElement input, string author)
    {
        string? Given(string key) => input.TryGetProperty(key, out var value) ? value.GetString() : null;
        var withdraw = input.TryGetProperty("withdraw", out var flag) && flag.GetBoolean();
        var (text, why, replaces) = (Given("text"), Given("why") ?? "", Given("replaces"));
        var old = replaces is null ? null : board.Guidance.Find(replaces) ?? throw new Refusal($"No lesson {replaces}.");
        // What a companion learned is changed where that companion is, at whatever place and in whatever role.
        if (old?.Companion is { } owner && owner != from.Companion) throw new Refusal("Change what a companion learned from where that companion works.");
        if (old is { Companion: null } && (old.Workspace != from.Workspace || old.Repository != from.Repository))
            throw new Refusal($"Lesson {old.Id} belongs to another place.");
        if (old?.Role is not null && old.Role != from.Role)
            throw new Refusal("Change a practice from its own role.");
        if (old is not null && (old.Withdrawn || board.Guidance.EndOf(old) is not null)) throw new Refusal(Ended(old), "changed");
        string? role, companion;
        if (withdraw)
        {
            if (old is null) throw new Refusal("Name the lesson to withdraw in replaces.");
            if (text is not null) throw new Refusal("A withdrawal takes no text.");
            (role, companion) = (old.Role, old.Companion);
        }
        else
        {
            if (text is null) throw new Refusal("Give the lesson's text.");
            (role, companion) = Given("audience") switch
            {
                "role" => (from.Role, null),
                "project" => (null, null),
                "companion" => (null, from.Companion ?? throw new Refusal("No companion works here to learn it. Give the lesson to the role or the project.")),
                null when old is not null => (old.Role, old.Companion),
                _ => throw new Refusal("Say whether the lesson is for the project, for the role or for the companion at work."),
            };
            if (old is not null && (old.Role, old.Companion) != (role, companion)) throw new Refusal("A replacement keeps the audience of the lesson it replaces.");
        }
        // Whose words a quotation is comes from the record, never from whoever quotes it. An agent can quote what reached it, the person anything said there.
        // A correction that quotes nothing keeps where the lesson came from.
        var quotes = input.TryGetProperty("quotes", out var cited)
            ? Lines.Cite(lines.With(author == Person ? lines.SaidIn(from.Heard) : lines.KnownIn(from.Heard), old?.Quotes), cited.Deserialize<Cited[]>(Wire)!) : withdraw ? null : old?.Quotes;
        // Work, not the agent, says whether the person said it: their own record, or their words there verbatim.
        var lesson = new Lesson(read.Message.Seq.ToString(CultureInfo.InvariantCulture), from.Task, from.Workspace, from.Repository, role,
            author, withdraw ? "" : text!, why, old?.Id, withdraw, writes.Clock.GetUtcNow())
            { Session = from.Session, Companion = companion, Seat = Services.Seat(read), PersonSaid = !withdraw && (author == Person || from.Said(text!)), Quotes = quotes };
        await AnswerAsync(read, _ => lesson, new Message(Learned, from.Session ?? from.Task) { Body = JsonSerializer.Serialize(lesson, Wire) });
    }

    // An agent goes by the guidance it was started with, and its role may hold no door to look further. The refusal is where it can read what holds now.
    string Ended(Lesson old)
    {
        var last = old;
        while (board.Guidance.EndOf(last) is { } next) last = next;
        return $"Lesson {old.Id} is no longer in effect. " + (last.Withdrawn ? "It was withdrawn."
            : $"Lesson {last.Id} took its place; name that one to change it. It says:\n{last.Text}");
    }
}
