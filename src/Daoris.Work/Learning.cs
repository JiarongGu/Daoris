using System.Globalization;
using System.Text.Json;
using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Runtime;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Work;

// Learning is one door for the person and for agents: a lesson names where it came from, who gave it, why and for whom, and
// changes only by a later lesson that replaces or withdraws it, so every version stays on record. A note stays a word on one task.
public sealed partial class WorkService
{
    /// <summary>Characters of one lesson, of its reason, and of one audience's lessons in effect in one place.</summary>
    internal const int LessonText = 1000, LessonWhy = 300, LessonRoom = 4000;

    async Task LearnAsync(Read read, BoardItem task, JsonElement input, string author, string? session)
    {
        string? Given(string key) => input.TryGetProperty(key, out var value) ? value.GetString() : null;
        var withdraw = input.TryGetProperty("withdraw", out var flag) && flag.GetBoolean();
        var (text, why, replaces) = (Given("text"), Given("why")!, Given("replaces"));
        if (session is null && author != Person) throw new Refusal("Only the person or the agent holding the work can learn from it.");
        // A reader or helper has no task of its own to learn from; the writer holding it does.
        if (session is not null && task.Holder != session) throw new Refusal("Learn only from work you hold.");
        if (why.Length > LessonWhy) throw new Refusal($"Keep why within {LessonWhy} characters.");
        var old = replaces is null ? null : board.Lessons.FirstOrDefault(l => l.Id == replaces) ?? throw new Refusal($"No lesson {replaces}.");
        if (old is not null && (old.Workspace != task.Workspace || old.Repository != task.Repository))
            throw new Refusal($"Lesson {old.Id} belongs to another place.");
        if (old is not null && !board.InEffect(old))
            throw new Refusal($"Lesson {old.Id} is no longer in effect. Read the version in effect and name that.", "changed");
        if (old is not null && old.Role is not null && old.Role != task.Role)
            throw new Refusal("Change a practice from a task of its role.");
        if (session is not null && old is not null && (old.Author == Person || old.Role is null))
            throw new Refusal("Only the person can change project guidance or what the person recorded.");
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
            if (text.Length > LessonText) throw new Refusal($"Keep a lesson within {LessonText} characters.");
            role = Given("audience") switch
            {
                "role" => task.Role,
                "project" => null,
                null when old is not null => old.Role,
                _ => throw new Refusal("Say whether the lesson is for the project or for the role."),
            };
            if (old is not null && old.Role != role) throw new Refusal("A replacement keeps the audience of the lesson it replaces.");
            // An agent's own judgement is its role's practice; the project's guidance is the person's, so an agent can only
            // carry the person's words over, and Work, not the agent, says where they come from.
            if (session is not null && role is null && !Board.PersonSaid(task, text))
                throw new Refusal("Project guidance from an agent must quote the person's own words in this request exactly. "
                    + "Keep your own experience as practice for your role.");
        }
        var lesson = new Lesson(read.Message.Seq.ToString(CultureInfo.InvariantCulture), task.Id, task.Workspace, task.Repository, role,
            author, withdraw ? "" : text!, why, old?.Id, withdraw, writes.Clock.GetUtcNow()) { Seat = Services.Seat(read) };
        if (!withdraw)
        {
            static int Size(Lesson item) => Board.ForAssignment(item).AsInstruction().Length + 2;
            var held = board.InEffect(task.Workspace, task.Repository, role).Where(l => l.Id != old?.Id).Sum(Size);
            if (held + Size(lesson) > LessonRoom)
                throw new Refusal($"This place's {(role is null ? "project guidance" : $"practice for {role}")} is full "
                    + $"({held} of {LessonRoom} characters in effect). Replace or withdraw a lesson first.", "full");
        }
        await AnswerAsync(read, lesson, new Message(Learned, task.Id) { Body = JsonSerializer.Serialize(lesson, Wire) });
    }
}
