using System.Text.Json.Nodes;
using Xunit;

namespace Daoris.Host.Tests;

/// <summary>The window's first slice through the host executable and the stand-in shell: Home, a question that needs the owner, the owner's one press.</summary>
[Trait("Category", "Process")]
public class WindowTests
{
    /// <summary>A line whose builder asks a role nobody holds: its question reaches the owner. Returns the host, the window and the question's row.</summary>
    static async Task<JsonObject> AskedAsync(Home home)
    {
        var repo = home.NewRepo();
        await home.ServeAsync();
        await home.OkAsync("repo", "add", "r", repo.Folder);
        await home.OkAsync("account", "add", "claude-code", "a");
        await home.OkAsync("account", "sign-in", "a");
        await home.OkAsync("ask", "r", "Needs a review\nstub:tool ask {\"role\":\"reviewer\",\"words\":\"may I\"}");
        var opened = await home.Window.OpenAsync();
        if (WaitingQuestion(opened) is null)   // not asked yet: the host tells the open window when the question's row arrives
            await home.Window.WaitAsync("a question that needs the owner", m => (string?)m["type"] == "change"
                && m["upsert"]!.AsArray().Any(r => (string?)r!["kind"] == "question" && (string?)r["state"] == "NeedsYou"), home.Window.Received.ToList().IndexOf(opened));
        return await home.Window.OpenAsync();
    }

    static JsonObject? WaitingQuestion(JsonObject snapshot) =>
        snapshot["rows"]!.AsArray().Select(r => r!.AsObject()).FirstOrDefault(r => (string?)r["kind"] == "question" && (string?)r["state"] == "NeedsYou");

    [Fact]
    public async Task The_host_starts_the_shell_and_open_home_gets_a_snapshot_holding_a_question_that_needs_the_owner()
    {
        using var home = new Home();

        var snapshot = await AskedAsync(home);

        var rows = snapshot["rows"]!.AsArray().Select(r => r!.AsObject()).ToList();
        var waiting = rows.Single(r => (string?)r["id"] == "section/waiting");   // Waiting on you holds the question
        Assert.Contains(WaitingQuestion(snapshot)!["id"]!.GetValue<string>(), waiting["children"]!.AsArray().Select(c => c!.GetValue<string>()));
        Assert.Equal("home", (string?)snapshot["place"]);
        Assert.Contains(WaitingQuestion(snapshot)!["acts"]!.AsArray(), a => (string?)a!["verb"] == "yes");
    }

    [Fact]
    public async Task A_press_of_yes_answers_the_question_as_the_owner_and_the_change_that_follows_shows_it_answered()
    {
        using var home = new Home();
        var question = WaitingQuestion(await AskedAsync(home))!;
        var id = question["id"]!.GetValue<string>();

        var from = home.Window.Received.Count;
        var answer = await home.Window.PressAsync(id, "yes", question["version"]!.GetValue<long>());

        Assert.Equal("answer", (string?)answer["type"]);
        Assert.Equal("Done", (string?)answer["row"]!["state"]);
        var change = await home.Window.WaitAsync("the question answered in a change", m => (string?)m["type"] == "change"
            && m["upsert"]!.AsArray().Any(r => (string?)r!["id"] == id && (string?)r["state"] == "Done"), from);
        Assert.True(change["seq"]!.GetValue<long>() > home.Window.Received.First(m => (string?)m["type"] == "snapshot")["seq"]!.GetValue<long>());
    }

    [Fact]
    public async Task The_same_press_through_the_anonymous_pipe_is_refused_and_a_press_naming_a_stale_version_is_refused_by_its_unit()
    {
        using var home = new Home();
        var question = WaitingQuestion(await AskedAsync(home))!;
        var id = question["id"]!.GetValue<string>();
        var version = question["version"]!.GetValue<long>();

        var pipe = await home.OwnerPressAsync("answer", id.Replace("question/", ""), "yes", "ok");
        var stale = await home.Window.PressAsync(id, "yes", version - 1);

        Assert.False(pipe["ok"]!.GetValue<bool>());
        Assert.Equal("refusal", (string?)stale["type"]);
        Assert.Equal("work.refused.version", (string?)stale["words"]!["key"]);
        var again = WaitingQuestion(await home.Window.OpenAsync());
        Assert.NotNull(again);   // neither press answered it
        Assert.Equal(version, again!["version"]!.GetValue<long>());
    }

    [Fact]
    public async Task A_gap_in_the_sequence_is_answered_by_a_fresh_snapshot_that_holds_the_state_as_it_is()
    {
        using var home = new Home();
        var first = await AskedAsync(home);
        var question = WaitingQuestion(first)!;
        await home.Window.PressAsync(question["id"]!.GetValue<string>(), "yes", question["version"]!.GetValue<long>());

        var fresh = await home.Window.OpenAsync();   // the page saw a gap in `seq` and asks again

        Assert.True(fresh["seq"]!.GetValue<long>() > first["seq"]!.GetValue<long>());
        Assert.Null(WaitingQuestion(fresh));
        Assert.Contains(fresh["rows"]!.AsArray(), r => (string?)r!["id"] == question["id"]!.GetValue<string>() && (string?)r["state"] == "Done");
    }
}
