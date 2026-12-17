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
        var log = new[] { Start("a"), new Became("a", SessionState.Stopped).ToMessage(), Start("b"),
            Edit("pin"), Edit("mute"), Edit("rename", "Review {枝}"), Edit("group", "春"),
            Edit("groupBy", "named", row: "sessions"), Edit("select") };
        var views = new ViewService((_, _, through) => log.Select((m, i) => ((long)i + 1, new Stored(i + 1, null, default, m))));
        var pos = 0;
        foreach (var m in log)
        {
            pos++;
            if (views.Watch.Kinds.Contains(m.Kind))
                views.Watch.Row(new(new(pos, null, default, m), pos, 0, 0, null, false, default, false));
        }
        views.Watch.CaughtUp(pos);
        var opened = views.Open(new("workspace"));
        Assert.Equal("session/a", opened.Place);
        var list = opened.Rows.Single(r => r.Id == "sessions");
        Assert.Equal(["session/b", "session/a"], list.Children);
        Assert.Equal("named", Wire(list).GetProperty("groupBy").GetString());
        var first = opened.Rows.Single(r => r.Id == opened.Place);
        Assert.Equal(SessionSection.Earlier, first.Section);
        Assert.Equal("Review {枝}", first.Text);
        Assert.Equal("Check {枝}", first.Evidence.Request!.Brief);
        var prefs = Wire(first).GetProperty("navigation");
        Assert.True(prefs.GetProperty("pinned").GetBoolean());
        Assert.True(prefs.GetProperty("muted").GetBoolean());
        Assert.Equal("春", prefs.GetProperty("group").GetString());
    }

    static JsonElement Wire(Row row) => JsonSerializer.SerializeToElement(row, Messages.Json);

    [Fact]
    public void Seeing_an_older_position_cannot_clear_a_new_completion_or_a_manual_mark()
    {
        var (views, fold) = SnapshotTests.Watch();
        fold(Start("a"));
        views.Open(new("session/a"));
        JsonElement Change(Message message)
        {
            fold(message);
            return Wire(views.Paint()!.Upsert.Single(r => r.Kind == "session")).GetProperty("navigation");
        }
        var done = Change(new Became("a", SessionState.WaitingOnPerson).ToMessage());
        Assert.True(done.GetProperty("unread").GetBoolean());
        var pos = done.GetProperty("position").GetInt64();
        fold(new Became("a", SessionState.Working).ToMessage());
        fold(new Became("a", SessionState.Done).ToMessage());
        var behind = Change(Edit("seen", position: pos));
        Assert.True(behind.GetProperty("unread").GetBoolean());
        Assert.Equal(pos, behind.GetProperty("seen").GetInt64());
        var latest = behind.GetProperty("position").GetInt64();
        Assert.False(Change(Edit("seen", position: latest)).GetProperty("unread").GetBoolean());
        Assert.True(Change(Edit("unread")).GetProperty("unread").GetBoolean());
        fold(Edit("seen", position: pos));
        var again = Wire(views.Open(new("session/a")).Rows.Single(r => r.Kind == "session")).GetProperty("navigation");
        Assert.True(again.GetProperty("unread").GetBoolean());
        Assert.Equal(latest, again.GetProperty("seen").GetInt64());
    }
}
