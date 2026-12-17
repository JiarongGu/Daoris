using System.Text;
using Daoris.Copies;
using Daoris.Hal.Protocol;
using Daoris.Runtime;
using Daoris.Runtime.Tests;
using Daoris.Testing;
using Xunit;
using static Daoris.Runtime.SessionFact;

namespace Daoris.Views.Tests;

public sealed class InspectionTests
{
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
            { Files = [new("/work/copy/page.md", 31)] });
        var open = views.Open(new("session/s", Tail: 1));
        Assert.Equal("page.md", open.Rows.Single(r => r.Kind == "act").Evidence.Intent!.Files!.Single().Path);
        var saved = views.Inspect("session/s")!;
        Assert.Equal("copy", saved.Source.Lease);
        Assert.Equal("Keep {枝}", saved.Source.Brief);
        Assert.Equal("tested", Assert.Single(saved.Steps).Text);
        Assert.Equal("+枝", Assert.Single(saved.Artifacts).Text);
        Send(new ActEnded("s", id, ActEnd.Done, new(1, Entry.ActResult, "head", "results/s/6.txt")));
        Send(new Closed("s", "delivered"));
        var outputs = views.Inspect("session/s")!.Artifacts;
        Assert.Contains(outputs, a => a.Turn == 4 && a.Path == "page.md" && a.Line == 31);
        Assert.Contains(outputs, a => a.Turn == 4 && a.Kept == "results/s/6.txt");
        Assert.Contains(outputs, a => a.Text == "delivered");
        Assert.Null(views.Inspect("session/other"));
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
        var first = views.Inspect("session/s")!.Index(0).Index!;
        Assert.NotNull(first.Next);
        fold(new Reported("s", 1, 61, Patch: "latest").ToMessage());
        Assert.Equal("views.stale", views.Inspect("session/s")!.Index(first.Next.Value, first.Stamp).Refusal?.Words.Key);
    }

    [Fact]
    public async Task A_page_continues_across_utf8_but_never_into_a_replacement_or_missing_file()
    {
        await using var rig = await Rig.Open();
        var ct = Patience.Token;
        var root = Daoris.Hal.FilePath.Parse("/work/copy");
        await rig.Files.CreateFolderAsync(root);
        var file = root / "note.md";
        var text = string.Concat(Enumerable.Repeat("枝🌳", 19000));
        await rig.Files.WriteWholeAsync(file, Encoding.UTF8.GetBytes(text), ct);
        using var lease = (await new HalClient(rig.Window).OpenLeaseAsync(root.Text,
            rig.Clock.Now + FakeClock.Lease, cancel: ct)).OrThrow()!;
        var request = new CopyRead("note.md");
        async Task<PressReply> Read(CopyRead read) => PaneView.Project(await CopyFiles.ReadAsync(lease, read, ct));
        var first = (await Read(request)).Page!;
        Assert.NotNull(first.Next);
        var joined = first.Text;
        var page = first;
        while (page.Next is { } offset)
        {
            ct.ThrowIfCancellationRequested();
            page = (await Read(request with { Offset = offset, Stamp = first.Stamp })).Page!;
            joined += page.Text;
        }
        Assert.Equal(text, joined);
        var next = request with { Offset = first.Next.Value, Stamp = first.Stamp };
        await rig.Files.DeleteAsync(root, tree: true, ct);
        await rig.Files.CreateFolderAsync(root);
        await rig.Files.WriteWholeAsync(file, Encoding.UTF8.GetBytes(text), ct);
        var changed = await Read(next);
        Assert.Null(changed.Page);
        Assert.Equal("inspect.changed", changed.Refusal?.Words.Key);
        await rig.Files.DeleteAsync(file, ct: ct);
        Assert.Equal("inspect.missing", (await Read(request)).Refusal?.Words.Key);
        await rig.Files.WriteWholeAsync(file, Encoding.UTF8.GetBytes(text + "\nline two"), ct);
        Assert.Equal("line two", (await Read(request with { Line = 2 })).Page!.Text);
        Assert.Equal("inspect.line", (await Read(request with { Line = 3 })).Refusal?.Words.Key);
    }
}
