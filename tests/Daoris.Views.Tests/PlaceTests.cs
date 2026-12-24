using Daoris.Kernel;
using Daoris.Runtime;
using Xunit;
using static Daoris.Runtime.SessionFact;
using static Daoris.Views.Tests.TaskFacts;

namespace Daoris.Views.Tests;

/// <summary>Where each entry of the list belongs, and whom it answers to, from any place (#6443).</summary>
public sealed class PlaceTests
{
    static Row At(ViewService views, string place, string id) => views.Open(new(place)).Rows.Single(r => r.Id == id);

    [Fact]
    public void An_entry_names_its_workspace_room_and_repository_apart_and_no_folder_nobody_chose()
    {
        var (views, fold) = SnapshotTests.Watch();
        void Send(SessionFact fact) => fold(fact.ToMessage());
        fold(Open("room", repository: "", workspace: "garden", room: "beds", folder: ""));
        fold(Open("repo", repository: "garden", workspace: "home"));
        fold(Open("own", repository: "", folder: "/work/club"));
        fold(Open("free", repository: "", folder: ""));
        Send(new Requested("talk", "writer", new("garden", Room: "beds"), "/desk/conversations/talk", "Plan the beds", null) { Own = true });
        Send(new Requested("chosen", "writer", new(), "/work/club", "Tidy the list", null));
        // Its folder is the checkout Daoris made for the task, which is nobody's project.
        Send(new Requested("w", "writer", new("home", "garden"), "/desk/copies/1", "Build it", null) { Task = "repo", Lease = "1" });
        Send(new Requested("p", "writer", new("garden", Room: "beds"), "/desk/copies/2", "Write it", null) { Task = "room", Lease = "2" });
        Send(new Requested("c", "writer", new(), "/work/club", "Write there", null) { Task = "own", Lease = "3" });

        var rows = views.Open(new("home")).Rows.ToDictionary(r => r.Id);
        (string?, string?, string?) Of(string id) => (rows[id].Groups!.Repository, rows[id].Groups!.Workspace, rows[id].Groups!.Room);
        Assert.Equal((null, "garden", "beds"), Of("task/room"));
        Assert.Equal(("garden", "home", null), Of("task/repo"));
        Assert.Equal(("/work/club", null, null), Of("task/own"));
        Assert.Equal((null, null, null), Of("task/free"));
        Assert.Equal((null, "garden", "beds"), Of("session/talk"));
        Assert.Equal(("/work/club", null, null), Of("session/chosen"));
        Assert.Equal(("garden", "home", null), Of("session/w"));
        Assert.Equal((null, "garden", "beds"), Of("session/p"));
        Assert.Equal(("/work/club", null, null), Of("session/c"));
    }

    [Fact]
    public void A_part_in_another_project_names_the_request_it_answers_from_every_place()
    {
        var (views, fold) = SnapshotTests.Watch();
        fold(Open("lead", repository: "", folder: ""));
        fold(Open("part", parent: "lead", repository: "site", workspace: "web"));
        fold(Open("other", repository: "", folder: ""));
        var away = At(views, "task/other", "task/part");
        Assert.Null(away.Task);
        Assert.Equal(("task/lead", "web", "site"), (away.Answers, away.Groups!.Workspace, away.Groups.Repository));
        Assert.Null(At(views, "task/other", "task/lead").Answers);
        Assert.Equal("task/lead", At(views, "home", "task/part").Answers);
    }

    [Fact]
    public void A_search_in_a_workspace_finds_the_work_that_has_no_repository_there()
    {
        var (views, fold) = SnapshotTests.Watch();
        void Talk(string id, Configuration.Place place)
        {
            fold(new Requested(id, "writer", place, "/desk/conversations/" + id, "Beds", null) { Own = true }.ToMessage());
            fold(new Entered(id, new(1, Entry.Said, "海棠")).ToMessage());
        }
        Talk("a", new("garden"));
        Talk("b", new("home", "shed"));
        Assert.Equal("session/a", Assert.Single(views.Recall("海棠", "garden").Places).Place);
        Assert.Equal("session/b", Assert.Single(views.Recall("海棠", "shed").Places).Place);
    }
}
