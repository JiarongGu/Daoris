using System.Globalization;
using System.Text.Json;
using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Runtime;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Work;

// Learning is one door for the person and for agents given it by their role: a lesson names where it came from, who gave it,
// why, for whom and whether the person said it, and changes only by a later lesson that replaces or withdraws it, whoever
// recorded the version in effect, so every version stays on record. A note stays a word on one task.
public sealed partial class WorkService
{
    async Task LearnAsync(Read read, BoardItem task, JsonElement input, string author, string? session)
    {
        string? Given(string key) => input.TryGetProperty(key, out var value) ? value.GetString() : null;
        var withdraw = input.TryGetProperty("withdraw", out var flag) && flag.GetBoolean();
        var (text, why, replaces) = (Given("text"), Given("why")!, Given("replaces"));
        // A reader or helper has no task of its own to learn from; the writer holding it does.
        if (session is not null && task.Holder != session) throw new Refusal("Learn only from work you hold.");
        var old = replaces is null ? null : board.Lessons.FirstOrDefault(l => l.Id == replaces) ?? throw new Refusal($"No lesson {replaces}.");
        if (old is not null && (old.Workspace != task.Workspace || old.Repository != task.Repository))
            throw new Refusal($"Lesson {old.Id} belongs to another place.");
        if (old is not null && !board.InEffect(old))
            throw new Refusal($"Lesson {old.Id} is no longer in effect. Read the version in effect and name that.", "changed");
        if (old is not null && old.Role is not null && old.Role != task.Role)
            throw new Refusal("Change a practice from a task of its role.");
        string? role;
        if (withdraw)
        {
            if (old is null) throw new Refusal("Name the lesson to withdraw in replaces.");
            if (text is not null) throw new Refusal("A withdrawal takes no text.");
            role = old.Role;
        }
        else
        {
            if (text is null) throw new Refusal("Give the lesson's text.");
            role = Given("audience") switch
            {
                "role" => task.Role,
                "project" => null,
                null when old is not null => old.Role,
                _ => throw new Refusal("Say whether the lesson is for the project or for the role."),
            };
            if (old is not null && old.Role != role) throw new Refusal("A replacement keeps the audience of the lesson it replaces.");
        }
        // Work, not the agent, says whether the person said it: their own record, or their words in this request verbatim.
        var lesson = new Lesson(read.Message.Seq.ToString(CultureInfo.InvariantCulture), task.Id, task.Workspace, task.Repository, role,
            author, withdraw ? "" : text!, why, old?.Id, withdraw, writes.Clock.GetUtcNow())
            { Seat = Services.Seat(read), PersonSaid = !withdraw && (author == Person || Board.PersonSaid(task, text!)) };
        await AnswerAsync(read, lesson, new Message(Learned, task.Id) { Body = JsonSerializer.Serialize(lesson, Wire) });
    }
}
