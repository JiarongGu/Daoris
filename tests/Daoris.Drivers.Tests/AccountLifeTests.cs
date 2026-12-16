using System.Text.Json.Nodes;
using Daoris.Kernel;
using Xunit;

namespace Daoris.Drivers.Tests;

/// <summary>What removes an account, and the words a sign-in that stops says why (the stub plays the agent; no real adapter runs).</summary>
[Trait("Category", "Process")]
public class AccountLifeTests : IAsyncLifetime
{
    readonly Harness h = new();

    public Task InitializeAsync() => Task.CompletedTask;
    public Task DisposeAsync() => h.DisposeAsync().AsTask();

    static string Say(SignInResult v) => v.Words.Key;

    [Fact]
    public void A_remove_deletes_the_record_and_the_account_s_own_folder_and_its_number_is_never_reused()
    {
        var profile = h.Home("profile");
        var accounts = new Accounts(new FileStore(h.Home("store2")), h.Clock, profile);
        var own = h.Home("own-home");
        File.WriteAllText(Path.Combine(Directory.CreateDirectory(own).FullName, "sign-in"), "x");
        var first = accounts.Add(AgentId.ClaudeCode, own);

        accounts.Remove(first);

        Assert.Empty(accounts.List());
        Assert.False(Directory.Exists(own));
        Assert.Equal("Claude Code 2", accounts.Find(accounts.Add(AgentId.ClaudeCode, h.Home("again")).Value)!.Tag);   // 1 was issued: a number is never reused, though the account holding it is gone
        Assert.Throws<KeyNotFoundException>(() => accounts.Remove(first));
    }

    [Fact]
    public async Task A_start_pinned_to_a_removed_account_is_refused_as_one_switched_off_is_and_names_no_path()
    {
        var gone = h.Accounts.Add(TestAgents.Stub, h.Home("gone"));
        var off = h.Accounts.Add(TestAgents.Stub, h.Home("off"));
        h.Accounts.Switch(off, false);
        h.Accounts.Remove(gone);

        var refusedRemoved = await Assert.ThrowsAsync<InvalidOperationException>(() => h.Fleet.StartAsync(h.Request("stub:say hi", account: gone), CancellationToken.None));
        var refusedOff = await Assert.ThrowsAsync<InvalidOperationException>(() => h.Fleet.StartAsync(h.Request("stub:say hi", account: off), CancellationToken.None));
        Assert.Contains("removed", refusedRemoved.Message);
        Assert.Contains("switched off", refusedOff.Message);
        Assert.DoesNotContain(h.Home("gone"), refusedRemoved.Message);
    }

    static JsonObject Initialized(params JsonObject[] methods) => new()
    {
        ["result"] = new JsonObject
        {
            ["protocolVersion"] = 1, ["authMethods"] = new JsonArray(methods.Select(m => (JsonNode)m).ToArray()),
            ["agentCapabilities"] = new JsonObject { ["loadSession"] = true, ["sessionCapabilities"] = new JsonObject { ["resume"] = new JsonObject() } },
        },
    };

    static JsonObject OwnLogin => new() { ["id"] = "chat-gpt", ["name"] = "ChatGPT" };

    // What an ACP agent's own login (`authenticate`) can come to without a word of its own, each said on the card (read in AcpTransport: the method list, the login, the wait, the process).
    [Theory]
    [InlineData("none", AccountWords.StoppedNoMethod)]          // the adapter offers no login that bills no use: once a bare "signed out"
    [InlineData("login-die", AccountWords.StoppedEnded)]        // the adapter ended during the sign-in: once "could not be asked"
    [InlineData("login-crashed", AccountWords.StoppedLogin)]    // its login failed for a reason other than authentication: once "could not be asked"
    [InlineData("login-hold", AccountWords.StoppedTimeout)]     // the owner never finished, or the adapter never said: once "could not be asked", ten minutes later
    public async Task Each_way_an_agent_s_own_login_can_stop_without_the_agent_saying_so_says_why_on_the_card(string how, string words)
    {
        var home = h.Home("a");
        Directory.CreateDirectory(home);
        var methods = how == "none" ? [new JsonObject { ["id"] = "console-login", ["name"] = "Console" }] : new[] { OwnLogin };
        File.WriteAllText(Path.Combine(home, "replay.json"), new JsonObject { ["initialize"] = Initialized(methods) }.ToJsonString());
        foreach (var file in (how == "none" ? "" : how).Split(',', StringSplitOptions.RemoveEmptyEntries).Append("signed-out")) File.WriteAllText(Path.Combine(home, file), "");
        var id = h.Accounts.Add(TestAgents.StubReplay, home);
        var rows = new AccountRows(h.Accounts, h.Fleet, h.Clock);

        var signing = rows.SignInAsync(id, CancellationToken.None);
        if (how == "login-hold")   // nobody finishes: once the sign-in's deadline is set, the fleet's own limit passes on its clock
        {
            var limit = new AgentFleetOptions().SignInTimeout;
            await h.Clock.UntilWaiting(h.Clock.Now + limit, Patience.Token);
            h.Clock.Now += limit;
        }
        var verdict = await signing.WaitAsync(Harness.Guard);

        Assert.False(verdict.SignedIn);
        Assert.Equal(words, Say(verdict));
    }
}
