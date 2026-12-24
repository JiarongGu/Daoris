using System.Text.Json;
using Daoris.Delivery;
using Daoris.Kernel;
using Daoris.Runtime;
using static Daoris.Runtime.Protocol.RuntimeProtocol;
using static Daoris.Work.WorkProtocol;

namespace Daoris.Work.Facts.Tests;

// A reader that is no part of Daoris: it has the record and this package, and gives the board every fact it watches.
public sealed class BoardTests
{
    [Fact]
    public void A_direct_attachment_is_not_lost_to_a_longer_name_in_the_handed_files()
    {
        KeptFile older = new("plan.xlsx.old", "results/4/1/plan.xlsx.old", 9);
        KeptFile today = new("plan.xlsx", "results/4/1/plan.xlsx", 19);
        var told = Material.Read($"- {older.Name}: {older.Place}", [older, today]);
        Assert.Equal(today, Assert.Single(told.Materials).File);
    }

    readonly Board board = new();
    long seq;

    Board.Step On(Message message)
    {
        var row = new Stored(++seq, null, DateTimeOffset.UnixEpoch.AddMinutes(seq), message);
        return Board.Watched.Contains(message.Kind) ? board.Take(row) : default;
    }

    Board.Step On(SessionFact fact) => On(fact.ToMessage());

    static Message Task(string kind, string id, string body = "", string? text = null) => new(kind, id) { Body = body, Text = text };

    void Opens(string id, object asked, string author = Person) =>
        On(Task(WorkProtocol.Opened, id, JsonSerializer.Serialize(asked, JsonSerializerOptions.Web)) with { Attrs = Attrs.None.With("author", author) });

    // A writer takes the task up in a session of its own.
    void Starts(string id, string session)
    {
        On(Task(Staffing, id, text: "open"));
        On(new SessionFact.Requested(session, "writer", new(), "/room", "", null) { Task = id, Lease = session });
        On(Task(Claimed, id, session));
    }

    // What it hands back is the answer of a part, with nothing to check at its place.
    void Answers(string id, string session, string text)
    {
        On(new SessionFact.Closed(session, text));
        On(Task(Checking, id, session, text) with { Attrs = Attrs.None.With("affected", Value.List([])).With("coverage", JsonSerializer.Serialize(new DependencyCoverage(), JsonSerializerOptions.Web)) });
        On(Task(Returning, id, "done"));
        On(Task(Returned, id));
    }

    static string[] Ids(IEnumerable<BoardItem> tasks) => [.. tasks.Select(t => t.Id)];

    [Fact]
    public void Work_handed_out_from_a_conversation_and_across_projects_reads_the_same_way()
    {
        On(new SessionFact.Requested("talk", "planner", new("lake"), "/desk", "周日去看水鸟。", null) { From = Person });
        Opens("bird", new { repository = "", folder = "", branch = "", title = "水鸟", brief = "几点去好？", role = "guide", workspace = "lake", conversation = "talk" }, "session:talk");
        Opens("lead", new { repository = "app", folder = "/app", branch = "main", title = "Release", brief = "Ship it", role = "builder" });
        Starts("bird", "s1");
        Starts("lead", "s2");
        Opens("own", new { repository = "app", folder = "/app", branch = "main", title = "Notes", brief = "Write them", role = "writer", parent = "lead", within = true }, "session:s2");
        Opens("lib", new { repository = "lib", folder = "/lib", branch = "main", title = "Fix", brief = "Fix the call", role = "builder", parent = "lead" }, "session:s2");

        // Who has it, where it works and what each waits for.
        Assert.Equal(("s1", "talk"), (board["bird"].Holder, board.ConversationOf(board["bird"])));
        Assert.Equal(["own", "lib"], board["lead"].WaitingFor);
        Assert.Equal(["lead", "own", "lib"], Ids(board.Walk(board["lead"])));
        Assert.Equal(["lead", "own"], Ids(board.Line(board["lead"])));
        Assert.Equal(["lib"], Ids(board.Heads("lib")));
        Assert.Equal("lead", board.Root(board["lib"]).Id);
        // Between its turns the lead waits for its parts, and nobody has taken the first of them up.
        Standing? Resting(string session) => new(Stand.Person, "reply");
        var stands = board.StandingOf(board["lead"], Resting);
        Assert.Equal((Stand.Colleague, "task/own"), (stands.Is, stands.On));

        // What the person says to a writer is on its task, for whoever takes that up next.
        var (before, after) = On(new SessionFact.Entered("s2", new(4, Entry.Message, "先发测试版。", From: Person)));
        Assert.Equal((0, 1), (before!.Notes.Count, after!.Notes.Count));
        Assert.Contains("[person]\n先发测试版。", Grounds.Request(board["lead"]).Text);

        Starts("lib", "s3");
        Answers("lib", "s3", "The call is fixed.");
        Assert.Equal(["own"], board["lead"].WaitingFor);
        Assert.Equal(["lib", "lead"], Ids(board.Touched));
        Assert.Contains("Task lib (Fix): builder of lib, run by s3, replied:\nThe call is fixed.", Grounds.Reply(board["lib"], board["lead"]).Text);
        Answers("bird", "s1", "清晨六点。");
        var part = Assert.Single(board.HandedOutBy("talk"));
        Assert.Equal((true, false, "清晨六点。"), (part.Answered, Board.Awaited(part), part.Draft!.Text));
    }

    [Fact]
    public void A_file_taken_back_from_a_conversation_that_continues_another_is_taken_back_from_the_part_it_went_to()
    {
        KeptFile sheet = new("表.xlsx", "attachments/1/表.xlsx", 9);
        var brief = "按这张表。";
        On(new SessionFact.Requested("again", "planner", new("lake"), "/desk", brief, null) { From = Person, Files = [sheet] });
        On(new SessionFact.Branched("again", [new(2, 2, default)]));
        On(new SessionFact.Entered("again", new(3, Entry.Message, brief, From: Person) { Files = [sheet] }));
        Opens("times", new { repository = "", folder = "", branch = "", title = "时间", brief = "核对时间。", role = "guide", conversation = "again",
            materials = new[] { new { name = sheet.Name, text = "", file = sheet } } }, "session:again");
        On(new SessionFact.Unsaid("again", 3));
        Assert.Empty(board["times"].Materials);
        Assert.Equal(["times"], Ids(board.Touched));
    }

    [Fact]
    public void Reading_the_work_brings_none_of_what_carries_it_out()
    {
        var needs = typeof(Board).Assembly.GetReferencedAssemblies().Select(a => a.Name!).Where(n => n.StartsWith("Daoris.", StringComparison.Ordinal)).Order();
        Assert.Equal(["Daoris.Configuration.Protocol", "Daoris.Delivery.Facts", "Daoris.Kernel", "Daoris.Runtime.Context", "Daoris.Runtime.Facts", "Daoris.Runtime.Protocol"], needs);
    }
}
