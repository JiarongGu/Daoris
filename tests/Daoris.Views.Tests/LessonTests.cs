using System.Text.Json;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Daoris.Work;
using Xunit;
using static Daoris.Views.Tests.TaskFacts;

namespace Daoris.Views.Tests;

public sealed class LessonTests
{
    static readonly DateTimeOffset Day = new(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);

    static Lesson Lesson(string id, string task, string text, string why, string? role = null, string? replaces = null,
        bool withdrawn = false, string repository = "lib", string author = "person") =>
        new(id, task, null, repository, role, author, text, why, replaces, withdrawn, Day);

    static Message Learned(Lesson lesson) =>
        new(RuntimeProtocol.Learned, lesson.Task) { Body = JsonSerializer.Serialize(lesson, Messages.Json) };

    [Fact]
    public void A_finished_task_shows_its_scopes_lessons_with_their_history_and_repaints_when_another_task_learns()
    {
        var (views, fold) = Submitted();
        fold(new("task.returning@1", "a") { Body = "abandoned" });
        fold(new("task.returned@1", "a"));
        fold(Open("b"));
        fold(Open("c", repository: "other"));
        var watched = views.Open(new("home")).Rows.Single(r => r.Id == "task/a");
        Assert.Contains("learn", watched.Acts);
        Assert.Empty(watched.Task!.Lessons);

        fold(Learned(Lesson("10", "b", "Sign every preview 风过白桦", "The person asked for it") with { Seat = "console" }));
        var painted = views.Paint()!.Upsert;
        var shown = Assert.Single(painted.Single(r => r.Id == "task/a").Task!.Lessons);
        Assert.Equal(("task/b", "views.entry.console", "views.lesson.inForce", "views.lesson.project"),
            (shown.Source, shown.Author.Key, shown.State.Key, shown.Audience.Key));
        Assert.Equal(("Sign every preview 风过白桦", "The person asked for it", Day), (shown.Text, shown.Why, shown.At));
        Assert.DoesNotContain(painted, r => r.Id == "task/c" && r.Task!.Lessons.Count > 0);
        Assert.Null(views.Unavailable(new("task/a", watched.Task.Revision, "learn", null, "op")));

        fold(Learned(Lesson("11", "b", "Read the column first", "Own habit", role: "b", author: "session:42")));
        fold(Learned(Lesson("12", "b", "Sign 风过白桦 at the end", "Clearer", replaces: "10")));
        fold(Learned(Lesson("13", "a", "", "Wrong project", replaces: "12", withdrawn: true)));
        var lessons = views.Open(new("home")).Rows.Single(r => r.Id == "task/a").Task!.Lessons;
        Assert.Equal(["13:views.lesson.withdrawal", "12:views.lesson.withdrawn", "10:views.lesson.replaced"],
            lessons.Select(l => $"{l.Id}:{l.State.Key}"));
        Assert.Equal(("13", "12"), (lessons[1].ReplacedBy, lessons[0].Replaces));
        var other = views.Open(new("home")).Rows.Single(r => r.Id == "task/b").Task!.Lessons;
        Assert.Equal("views.lesson.role", other.Single(l => l.Id == "11").Audience.Key);

        fold(Learned(Lesson("14", "b", "A useful convention", "Our experience", author: "session:42")));
        fold(Learned(Lesson("15", "b", "The deadline", "From the request", author: "session:42") with { PersonSaid = true }));
        var shared = views.Open(new("home")).Rows.Single(r => r.Id == "task/a").Task!.Lessons;
        Assert.Equal(["views.lesson.quoted", "views.lesson.shared"], shared.Take(2).Select(l => l.Audience.Key));
    }

    [Fact]
    public void A_lesson_names_the_sessions_that_opened_with_it_and_plain_work_keeps_its_own_scope()
    {
        var (views, fold) = SnapshotTests.Watch();
        fold(Open("a", repository: ""));
        fold(Open("b", repository: ""));
        fold(Open("c"));
        var lesson = Lesson("5", "a", "Write the byline", "Asked once", repository: "");
        fold(Learned(lesson));
        fold(new SessionFact.Requested("41", "b", new(), "/work", "write", null) { Task = "b", Lessons = [lesson] }.ToMessage());
        fold(new SessionFact.Requested("42", "b", new(), "/work", "write", null) { Task = "b", Lessons = [lesson] }.ToMessage());
        fold(new SessionFact.Opened("42", 1, "b", new(), null, 1).ToMessage());
        fold(new SessionFact.Entered("42", new(1, Entry.Instructions, lesson.Text)).ToMessage());
        fold(new SessionFact.Became("42", SessionState.Queued).ToMessage());
        var queued = views.Open(new("home")).Rows.Single(r => r.Id == "task/b");
        Assert.Empty(Assert.Single(queued.Task!.Lessons).Sessions);

        fold(new SessionFact.RunOpened("42", 1, new("p"), null, Opening.Cold, Seeding.Native, [new(1, 1)], 100, 4).ToMessage());
        var rows = views.Open(new("home")).Rows;
        var used = Assert.Single(rows.Single(r => r.Id == "task/b").Task!.Lessons);
        Assert.Equal(["session/42"], used.Sessions);
        Assert.Empty(rows.Single(r => r.Id == "task/c").Task!.Lessons);
    }

    [Fact]
    public void A_lesson_from_a_direct_conversation_shows_at_its_place_and_names_who_received_a_change_with_the_persons_words()
    {
        var (views, fold) = SnapshotTests.Watch();
        fold(Open("a", repository: ""));
        fold(new SessionFact.Requested("50", "b", new(), "/work", "talk", null).ToMessage());
        var lesson = Lesson("5", "", "Write the byline", "Settled there", repository: "") with { Session = "50" };
        fold(new(RuntimeProtocol.Learned, "50") { Body = JsonSerializer.Serialize(lesson, Messages.Json) });
        BoardLesson Shown() => Assert.Single(views.Open(new("home")).Rows.Single(r => r.Id == "task/a").Task!.Lessons);
        Assert.Equal(("session/50", 0), (Shown().Source, Shown().Sessions.Count));

        fold(new SessionFact.Entered("50", new(1, Entry.Brief, "talk")).ToMessage());
        fold(new SessionFact.RunOpened("50", 1, new("p"), null, Opening.Cold, Seeding.Native, [], 100, 0).ToMessage());
        fold(new SessionFact.Entered("50", new Entry(3, Entry.Message, "Go on", From: "person") { Lessons = [lesson] }).ToMessage());
        Assert.Empty(Shown().Sessions);
        fold(new SessionFact.TurnStarted("50", 1, 1, 3).ToMessage());
        Assert.Equal(["session/50"], Shown().Sessions);
    }
}
