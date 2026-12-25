using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Xunit;
using static Daoris.Runtime.SessionFact;

namespace Daoris.Views.Tests;

public sealed class InspectionTests
{
    static PressReply Index(ViewService views, long offset = 0, string? stamp = null) =>
        views.Inspect("session/s", new("", offset, stamp, "index"))!.Reply!;

    [Fact]
    public void An_intermediate_result_belongs_to_its_turn_and_stays_in_the_output_index()
    {
        var (views, fold) = SnapshotTests.Watch();
        void Send(SessionFact fact) => fold(fact.ToMessage());
        var act = new ActId(1, 1, "give");
        Send(new Requested("s", "writer", new(), "/work", "begin", null));
        Send(new Entered("s", new(1, Entry.Brief, "begin")));
        Send(new RunOpened("s", 1, new("p"), null, Opening.Cold, Seeding.Native, [], 100, 0));
        Send(new TurnStarted("s", 1, 1, 1));
        Send(new Entered("s", new(2, Entry.Message, "next", From: RuntimeProtocol.Person)));
        Send(new ActIntended("s", act, ActClass.Door, Session.HandBack, "one", Catch.Decided));
        Send(new ActEnded("s", act, ActEnd.Done, new(3, Entry.ActResult, "ok")));
        Send(new TurnEnded("s", 1, 1, null, "yielded"));
        Send(new Entered("s", new(4, Entry.Said, "one")));
        Send(new TurnStarted("s", 1, 2, 2));
        Send(new TurnEnded("s", 1, 2, null, "yielded"));
        Send(new Closed("s", "two"));
        var lines = views.Open(new("session/s")).Rows.Select(r => r.Id).ToList();
        Assert.Equal(["two", "one"], Index(views).Index!.Artifacts.Where(a => a.Kind == "handBack").Select(a => a.Text));
        Assert.Equal(["session/s/entry/4", "session/s/turn/1"], lines.Where(l => l is "session/s/entry/4" or "session/s/turn/1"));
    }

    [Fact]
    public void Inspection_replays_reports_outside_the_tail_and_keeps_turn_and_source_on_live_outputs()
    {
        var (views, fold) = SnapshotTests.Watch();
        void Send(SessionFact fact) => fold(fact.ToMessage());
        Send(new Requested("s", "builder", new(), "/work/copy", "Keep {枝}", null) { Lease = "copy" });
        Send(new Reported("s", 1, 3, [new("draft", "pending")]));
        Send(new Reported("s", 1, 3, [new("tested", "completed")]));
        Send(new Reported("s", 1, 3, Patch: "+枝"));
        Send(new Requested("other", "builder", new(), "/work/other", "another", null));
        Send(new Reported("other", 1, 3, Patch: "unrelated"));
        var id = new ActId(1, 4, "write");
        Send(new ActIntended("s", id, ActClass.Write, null, "{}", Catch.Seen)
            { Files = [new("page.md", 31)] });
        var open = views.Open(new("session/s", Tail: 1));
        Assert.Equal("page.md", open.Rows.Single(r => r.Kind == "act").Did!.Path);
        var saved = views.Inspect("session/s", new(""))!;
        Assert.Equal("copy", saved.Browse!.Lease);
        Assert.Equal("Keep {枝}", open.Rows.Single(r => r.Id == "session/s").Evidence.Request!.Brief);
        var plan = views.Inspect("session/s", new("", Mode: "plan"))!.Reply!.Index!;
        Assert.Equal("tested", Assert.Single(plan.Steps).Text);
        Assert.Empty(plan.Artifacts);
        Assert.Equal("+枝", Assert.Single(Index(views).Index!.Artifacts).Text);
        Send(new ActEnded("s", id, ActEnd.Done, new(1, Entry.ActResult, "head", "results/s/6.txt") { Blob = "digest" }));
        Send(new Closed("s", "delivered"));
        var outputs = Index(views).Index!.Artifacts;
        Assert.Contains(outputs, a => a.Turn == 4 && a.Path == "page.md" && a.Line == 31);
        Assert.Contains(outputs, a => a.Turn == 4 && a.Kept == "results/s/6.txt");
        Assert.Contains(outputs, a => a.Text == "delivered");
        Assert.Null(views.Inspect("session/other", new("")));
    }

    [Fact]
    public void The_desk_follows_an_output_to_its_line_versions_what_was_handed_over_and_hears_of_new_outputs_from_the_page()
    {
        var (views, fold) = SnapshotTests.Watch();
        void Send(SessionFact fact) => fold(fact.ToMessage());
        static string Handing(params (string Name, string Text)[] files) =>
            global::Daoris.Work.Material.Render(files.Select(f => new global::Daoris.Work.Material(f.Name, f.Text)));
        var brief = "校对" + Handing(("潮汐.csv", "08:45\n"), ("空.txt", ""));
        Send(new Requested("s", "builder", new(), "/work", brief, null));
        Send(new Entered("s", new(1, Entry.Brief, brief)));
        views.Open(new("session/s"));
        PaneMaterial[] Handed() => [.. views.Inspect("session/s", new("", Mode: "materials"))!.Reply!.Index!.Materials!];
        long? Mark() => views.Open(new("session/s")).Rows.Single(r => r.Id == "place/session/s").Outputs;
        Assert.Equal([("潮汐.csv", 1, "08:45\n"), ("空.txt", 1, "")], Handed().Select(m => (m.Name, m.Revision, m.Text)));
        var attachment = Handed()[0];
        Assert.Equal("校对".Length, attachment.MessageEnd);
        Assert.Equal(brief, views.Open(new("session/s")).Rows.Single(row => row.Id == attachment.Source).Text);

        var before = Mark();
        var act = new ActId(1, 2, "write");
        Send(new ActIntended("s", act, ActClass.Write, null, "{}", Catch.Seen) { Files = [new("告示.md")] });
        Assert.Equal(before, Mark());
        Send(new ActEnded("s", act, ActEnd.Done, new(2, Entry.ActResult, "saved")));
        Assert.NotEqual(before, Mark());
        var lines = views.Open(new("session/s")).Rows.Select(r => r.Id).ToHashSet();
        Assert.All(Index(views).Index!.Artifacts, a => Assert.Contains(a.Source, lines));
    }

    [Fact]
    public void The_person_and_a_colleague_share_a_name_and_the_versions_the_colleague_was_told_stay_with_the_right_files()
    {
        var (views, fold) = SnapshotTests.Watch();
        void Send(SessionFact fact) => fold(fact.ToMessage());
        KeptFile File(string key) => new("表.csv", $"attachments/{key}/表.csv", 3);
        var (own, older, newer) = (File("ab"), File("cd"), File("ef"));
        Send(new Requested("s", "builder", new(), "/work", "核对", null) { Files = [own] });
        Send(new Entered("s", new(1, Entry.Brief, "核对") { Files = [own] }));
        var words = "两期" + new NamedFile(newer.Name, 3, "") { File = newer }.Written()
            + new NamedFile(older.Name, 2, "") { File = older }.Written();
        Send(new Entered("s", new(2, Entry.Question, words) { Files = [newer, older] }));
        views.Open(new("session/s"));
        var given = views.Inspect("session/s", new("", Mode: "materials"))!.Reply!.Index!.Materials!;
        Assert.Equal([(1, own.Path), (3, newer.Path), (2, older.Path)], given.Select(m => (m.Revision, m.File!.Path)));
        Assert.Equal("两期".Length, given[1].MessageEnd);
    }

    [Fact]
    public void A_file_that_was_given_opens_from_where_it_is_kept_in_each_version_and_nothing_else_of_the_home_does()
    {
        var (views, fold) = SnapshotTests.Watch();
        void Send(SessionFact fact) => fold(fact.ToMessage());
        var sheet = new KeptFile("表.xlsx", "attachments/ab/表.xlsx", 9);
        Send(new Requested("s", "builder", new(), "/work", "校对", null) { Files = [sheet] });
        Send(new Entered("s", new(1, Entry.Brief, "校对") { Files = [sheet] }));
        Send(new Entered("s", new(2, Entry.Message, "换一版", From: RuntimeProtocol.Person) { Files = [sheet with { Path = "attachments/cd/表.xlsx" }] }));
        views.Open(new("session/s"));
        var given = views.Inspect("session/s", new("", Mode: "materials"))!.Reply!.Index!.Materials!;
        Assert.Equal([("表.xlsx", 1, sheet.Path), ("表.xlsx", 2, "attachments/cd/表.xlsx")], given.Select(m => (m.Name, m.Revision, m.File!.Path)));
        (string, string) Opened(string path) => views.Inspect("session/s", new(path, Mode: "save"), home: "/desk")!.Browse is { } at ? (at.Folder, at.Read.Path) : default;
        Assert.Equal(("/desk/attachments/ab", "表.xlsx"), Opened(sheet.Place));
        // Any other path is one in the session's own folder, however it is written.
        Assert.Equal(("/work", ".daoris/attachments/../machine.json"), Opened(".daoris/attachments/../machine.json"));
    }

    [Fact]
    public void Outputs_go_by_what_an_act_did_so_a_shell_read_is_a_read_and_a_failure_leaves_only_its_words()
    {
        var (views, fold) = SnapshotTests.Watch();
        fold(new Requested("s", "builder", new(), "/work", "build", null).ToMessage());
        void Act(string name, ActClass of, Deed does, ActEnd end, FileLocation file)
        {
            var act = new ActId(1, 1, name);
            fold(new ActIntended("s", act, of, null, name, Catch.Seen) { About = new(does), Files = [file] }.ToMessage());
            fold(new ActEnded("s", act, end, new(views.Open(new("session/s")).Rows.Count(r => r.Kind == "act"), Entry.ActResult, name)).ToMessage());
        }
        Act("cat", ActClass.Run, Deed.Read, ActEnd.Done, new("read.md"));
        Act("mv", ActClass.Write, Deed.Move, ActEnd.Done, new("old.md") { To = "new.md" });
        Act("rm", ActClass.Write, Deed.Delete, ActEnd.Done, new("gone.md"));
        Act("lost", ActClass.Read, Deed.Read, ActEnd.Failed, new("never.md"));
        var artifacts = Index(views).Index!.Artifacts;
        Assert.Equal([("output", "new.md"), ("read", "read.md")], artifacts.Where(a => a.Path != null).Select(a => (a.Kind, a.Path!)));
        Assert.Contains(artifacts, a => a.Text == "lost");
    }

    [Fact]
    public void A_file_newer_than_the_read_is_labelled_and_a_changed_output_list_cannot_continue_at_an_old_offset()
    {
        var (views, fold) = SnapshotTests.Watch();
        var clock = DateTimeOffset.UnixEpoch;
        Assert.Equal("inspect.newer", PaneView.Project(new(Modified: clock.AddSeconds(1)), clock).Warning?.Key);
        Assert.Null(PaneView.Project(new(Modified: clock), clock).Warning);
        fold(new Requested("s", "builder", new(), "/work", "build", null).ToMessage());
        for (int i = 1; i <= 60; i++) fold(new Reported("s", 1, i, Patch: "patch " + i).ToMessage());
        views.Open(new("session/s"));
        var first = Index(views).Index!;
        Assert.NotNull(first.Next);
        fold(new Reported("s", 1, 61, Patch: "latest").ToMessage());
        Assert.Equal("inspect.staleIndex", Index(views, first.Next.Value, first.Stamp).Refusal?.Words.Key);
    }

    [Fact]
    public void An_artifact_page_omits_the_plan_and_a_retracted_patch_invalidates_its_cursor_even_after_replacement()
    {
        var (views, fold) = SnapshotTests.Watch();
        fold(new Requested("s", "builder", new(), "/work", "build", null).ToMessage());
        fold(new Reported("s", 1, 1, [new("work", "pending")], Patch: "first").ToMessage());
        fold(new Reported("s", 1, 2, Patch: "last").ToMessage());
        views.Open(new("session/s"));
        var index = Index(views).Index!;
        Assert.Empty(index.Steps);
        fold(new Reported("s", 1, 1, Patch: "").ToMessage());
        fold(new Reported("s", 1, 1, Patch: "replacement").ToMessage());
        Assert.Equal("inspect.staleIndex", Index(views, 0, index.Stamp).Refusal?.Words.Key);
        Assert.Equal(["last", "replacement"], Index(views).Index!.Artifacts.Select(a => a.Text));
        var removed = views.Inspect("session/s", new(index.Artifacts[1].Seq.ToString(), Mode: "artifact"));
        Assert.Equal("inspect.missing", removed!.Reply!.Refusal?.Words.Key);
    }
}
