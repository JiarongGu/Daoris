using System.Text.Json;
using Daoris.Kernel;
using Daoris.Runtime;
using Xunit;
using static Daoris.Runtime.SessionFact;

namespace Daoris.Views.Tests;

public sealed class NavigationTests
{
    static Message Edit(string verb, string? text = null, long position = 0, string row = "session/a") =>
        new("window.navigation@1", row) { Body = JsonSerializer.Serialize(new { verb, text, position }) };
    static Message Start(string id) => new Requested(id, "reader", new("team", "garden"), "/work/garden", "Check {枝}", null).ToMessage();

    [Fact]
    public void Replay_restores_the_place_and_preferences_without_rewriting_the_brief_or_bumping_recency()
    {
        const long completed = 22;
        var messages = new[] { Start("a"), new Became("a", SessionState.Stopped).ToMessage(), Start("b"),
            Edit("pin"), Edit("mute"), Edit("rename", "Review {枝}"), Edit("group", "春"), Edit("archive"),
            Edit("groupBy", "named", row: "sessions"), Edit("select"), Edit("seen", position: completed) };
        var log = messages.Select((m, i) => (Pos: completed - 1 + i, Message: new Stored(i + 1, null, default, m))).ToList();
        var views = new ViewService((_, _, through) => log.Where(item => item.Pos <= through));
        void Watch((long Pos, Stored Message) item) =>
            views.Watch.Row(new(item.Message, item.Pos, 0, 0, null, false, default, false));
        log.ForEach(Watch);
        views.Watch.CaughtUp(log[^1].Pos);
        var opened = views.Open(new("workspace"));
        Assert.Equal("session/a", opened.Place);
        var list = opened.Rows.Single(r => r.Id == "sessions");
        Assert.Equal(["session/b", "session/a"], list.Children);
        Assert.Equal("named", list.GroupBy);
        var first = opened.Rows.Single(r => r.Id == opened.Place);
        Assert.Equal(SessionSection.Earlier, first.Section);
        Assert.Equal("Review {枝}", first.Text);
        Assert.Equal("Check {枝}", first.Evidence.Request!.Brief);
        Assert.True(first.Navigation is { Pinned: true, Muted: true, Archived: true, Group: "春", Position: completed,
            Completed: completed, Seen: completed, Unread: false });

        var queued = log[^1].Pos + 1;
        log.Add((queued, new(log.Count + 1, null, default, new Became("a", SessionState.Queued).ToMessage())));
        Watch(log[^1]);
        var before = views.Paint()!.Upsert.Single(r => r.Id == opened.Place);
        views.Room("a", new("processors", 0.5, 1, "9"));
        var after = Assert.Single(views.Paint()!.Upsert);
        Assert.True(after.Version > before.Version);
        Assert.Equal(queued, after.Navigation!.Position);
        Assert.Equal(before.Navigation, after.Navigation);
        Assert.Null(views.Navigation(new(after.Id, after.Version, "seen", null, "ahead")));
        var restore = views.Navigation(new(after.Id, queued, "unarchive", null, "bring-back"));
        Assert.NotNull(restore);
        Watch((queued + 1, new(log.Count + 1, null, default, restore)));
        Assert.True(Assert.Single(views.Paint()!.Upsert).Navigation is { Archived: false, Pinned: true, Muted: true, Seen: completed });
    }

    [Fact]
    public void A_return_visit_keeps_the_anchor_even_when_new_entries_have_pushed_it_out_of_the_tail()
    {
        var (views, fold) = SnapshotTests.Watch();
        fold(Start("a"));
        for (var n = 1; n <= 6; ++n) fold(new Entered("a", new(n, Entry.Said, $"entry {n}")).ToMessage());
        var request = new OpenRequest("session/a", Tail: 2, Anchor: "session/a/entry/2");
        var page = views.Open(request).Rows.Single(r => r.Kind == "page");
        Assert.Equal(["place/session/a/earlier", "session/a/entry/2"], page.Children.Take(2));
        Assert.Equal("session/a/entry/6", page.Children[^1]);
    }

    [Fact]
    public void Seeing_an_older_position_cannot_clear_a_new_completion_or_a_manual_mark()
    {
        var (views, fold) = SnapshotTests.Watch();
        fold(Start("a"));
        views.Open(new("session/a"));
        SessionNavigation Change(Message message)
        {
            fold(message);
            return views.Paint()!.Upsert.Single(r => r.Kind == "session").Navigation!;
        }
        var done = Change(new Became("a", SessionState.WaitingOnPerson).ToMessage());
        Assert.True(done.Unread);
        var pos = done.Position;
        fold(new Became("a", SessionState.Working).ToMessage());
        fold(new Became("a", SessionState.Done).ToMessage());
        var behind = Change(Edit("seen", position: pos));
        Assert.True(behind.Unread);
        Assert.Equal(pos, behind.Seen);
        var latest = behind.Position;
        Assert.False(Change(Edit("seen", position: latest)).Unread);
        Assert.True(Change(Edit("unread")).Unread);
        fold(Edit("seen", position: pos));
        var again = views.Open(new("session/a")).Rows.Single(r => r.Kind == "session").Navigation!;
        Assert.True(again.Unread);
        Assert.Equal(latest, again.Seen);
        var update = Change(new Became("a", SessionState.Starting).ToMessage());
        Assert.True(Change(Edit("seen", position: update.Position)).Unread);
        var read = views.Navigation(new("session/a", update.Position, "seen", JsonSerializer.SerializeToElement(new { mark = again.Marked }), "read"));
        Assert.False(Change(read!).Unread);
        Change(Edit("unread"));
        var finished = Change(new Became("a", SessionState.Done).ToMessage());
        Assert.True(finished.Unread);
        Assert.False(Change(Edit("seen", position: finished.Position)).Unread);
    }
}
