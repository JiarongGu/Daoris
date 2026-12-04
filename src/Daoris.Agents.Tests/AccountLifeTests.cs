using System.Text.Json.Nodes;
using Daoris.Kernel;
using Xunit;

namespace Daoris.Agents.Tests;

/// <summary>What removes an account, and the words a sign-in that stops says why (the stub plays the agent; no real adapter runs).</summary>
[Trait("Category", "Process")]
public class AccountLifeTests : IDisposable
{
    readonly Harness h = new();

    public void Dispose() => h.Dispose();

    static string Say(SignInVerdict v) => v.Words.Key;

    [Fact]
    public void A_remove_deletes_the_record_and_the_account_s_own_folder_but_never_the_machine_s_own_sign_in_folder_and_its_number_is_never_reused()
    {
        var profile = h.Home("profile");
        var accounts = new Accounts(new FileStore(h.Home("store2")), h.Clock, profile);
        var own = h.Home("own-home");
        File.WriteAllText(Path.Combine(Directory.CreateDirectory(own).FullName, "sign-in"), "x");
        var machineFolder = Directory.CreateDirectory(Path.Combine(profile, ".claude")).FullName;
        File.WriteAllText(Path.Combine(machineFolder, "sign-in"), "x");
        var (first, machine) = (accounts.Add(AgentId.ClaudeCode, own), accounts.Add(AgentId.ClaudeCode, machineFolder));
        Assert.True(accounts.List().Single(a => a.Id == machine).Machine);

        accounts.Remove(first);
        accounts.Remove(machine);

        Assert.Empty(accounts.List());
        Assert.False(Directory.Exists(own));
        Assert.True(File.Exists(Path.Combine(machineFolder, "sign-in")));   // the machine's folder is the agent's own, not Daoris's copy
        Assert.Equal("claude-code #3", accounts.Find(accounts.Add(AgentId.ClaudeCode, h.Home("again")).Value)!.Tag);   // 1 and 2 were issued: a number is never reused, though the account holding the top one is gone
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

    AccountId SignedOutAccount(JsonObject initialize, params string[] files)
    {
        var home = h.Home("a");
        Directory.CreateDirectory(home);
        File.WriteAllText(Path.Combine(home, "replay.json"), new JsonObject { ["initialize"] = initialize }.ToJsonString());
        foreach (var file in files.Append("signed-out")) File.WriteAllText(Path.Combine(home, file), "");
        return h.Accounts.Add(TestAgents.StubReplay, home);
    }

    static JsonObject Initialized(params JsonObject[] methods) => new()
    {
        ["result"] = new JsonObject
        {
            ["protocolVersion"] = 1, ["authMethods"] = new JsonArray(methods.Select(m => (JsonNode)m).ToArray()),
            ["agentCapabilities"] = new JsonObject { ["loadSession"] = true, ["sessionCapabilities"] = new JsonObject { ["resume"] = new JsonObject() } },
        },
    };

    static JsonObject DeviceCode => new() { ["id"] = "chat-gpt-device-code", ["name"] = "ChatGPT (device code)" };

    // What Codex's device-code sign-in can come to without a word of its own, each now said on the card (read in AcpDoor: the method list, the elicitation, the login, the wait, the process).
    [Theory]
    [InlineData("none", AccountWords.StoppedNoMethod)]          // the adapter offers no login that bills no use (no device-code method): once a bare "signed out"
    [InlineData("login-elicit-form,login-hold", AccountWords.StoppedNoAddress)]   // it asked to show something that is no https address: once a wait of ten minutes with nothing to open
    [InlineData("login-die", AccountWords.StoppedEnded)]        // the adapter ended during the sign-in: once "could not be asked"
    [InlineData("login-crashed", AccountWords.StoppedLogin)]    // its login failed for a reason other than authentication: once "could not be asked"
    [InlineData("login-hold", AccountWords.StoppedTimeout)]     // the owner never finished, or the adapter never said: once "could not be asked", ten minutes later
    public async Task Each_way_a_device_code_sign_in_can_stop_without_the_agent_saying_so_says_why_on_the_card(string how, string words)
    {
        using var short_ = new Harness(with: o => o with { SignInTimeout = how == "login-hold" ? TimeSpan.FromMilliseconds(400) : TimeSpan.FromMinutes(5) });   // short only where the timeout is what is looked at: on a loaded machine a start can take longer
        var home = short_.Home("a");
        Directory.CreateDirectory(home);
        var methods = how == "none" ? [new JsonObject { ["id"] = "console-login", ["name"] = "Console" }] : new[] { DeviceCode };
        File.WriteAllText(Path.Combine(home, "replay.json"), new JsonObject { ["initialize"] = Initialized(methods) }.ToJsonString());
        foreach (var file in (how == "none" ? "" : how).Split(',', StringSplitOptions.RemoveEmptyEntries).Append("signed-out")) File.WriteAllText(Path.Combine(home, file), "");
        var id = short_.Accounts.Add(TestAgents.StubReplay, home);
        var rows = new AccountRows(short_.Accounts, short_.Fleet, short_.Clock);

        var verdict = await rows.SignInAsync(id, CancellationToken.None).WaitAsync(Harness.Guard);

        Assert.False(verdict.SignedIn);
        Assert.Equal(words, Say(verdict));
    }

    [Fact]
    public async Task A_device_code_message_with_no_code_in_it_is_shown_whole_with_its_address_not_as_a_link_alone()
    {
        var account = SignedOutAccount(Initialized(DeviceCode), "login-elicit-bare", "login-hold");
        var asked = new TaskCompletionSource<SignInAsk>();
        var signing = h.Fleet.SignInAsync(account, CancellationToken.None, null, a => asked.TrySetResult(a));

        var ask = await asked.Task.WaitAsync(Harness.Guard);

        Assert.Equal(("https://login.test/device", null, "Open the page and press continue"), (ask.Url, ask.Code, ask.Said));
        File.Delete(Path.Combine(h.Home("a"), "login-hold"));
        Assert.True(await signing.WaitAsync(Harness.Guard));
    }
}
