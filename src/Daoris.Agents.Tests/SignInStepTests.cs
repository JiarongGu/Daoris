using System.Text.Json.Nodes;
using Xunit;

namespace Daoris.Agents.Tests;

/// <summary>What a sign-in needs from the client for each agent's own login (recorded 2026-12-04 on claude-agent-acp 0.114.0 and codex-acp 2.12.1): Claude lists a login
/// method only for a client that declares terminal auth, and the method is a command the client runs (`_meta["terminal-auth"]`), which says where to sign in; Codex
/// lists its device-code login only for a client that can show an address (`elicitation.url`) and asks the client to show the address and one-time code.</summary>
[Trait("Category", "Process")]
public class SignInStepTests : IDisposable
{
    readonly Harness h = new();

    public void Dispose() => h.Dispose();

    static JsonObject Initialized(params JsonObject[] methods) => new()
    {
        ["result"] = new JsonObject
        {
            ["protocolVersion"] = 1, ["authMethods"] = new JsonArray(methods.Select(m => (JsonNode)m).ToArray()),
            ["agentCapabilities"] = new JsonObject { ["loadSession"] = true, ["sessionCapabilities"] = new JsonObject { ["resume"] = new JsonObject() } },
        },
    };

    // Claude 0.114.0's two terminal methods, as recorded: the command is the adapter's own program run with its login arguments.
    static JsonObject Terminal(string id, string flag) => new()
    {
        ["id"] = id, ["name"] = id, ["type"] = "terminal",
        ["_meta"] = new JsonObject { ["terminal-auth"] = new JsonObject { ["command"] = Harness.Stub, ["args"] = new JsonArray("login", "--cli", "auth", "login", flag), ["label"] = "Claude Login" } },
    };

    AccountId SignedOutAccount(JsonObject initialize, params string[] files)
    {
        var home = h.Home("a");
        Directory.CreateDirectory(home);
        File.WriteAllText(Path.Combine(home, "replay.json"), new JsonObject { ["initialize"] = initialize }.ToJsonString());
        foreach (var file in files.Append("signed-out")) File.WriteAllText(Path.Combine(home, file), "");
        return h.Accounts.Add(TestAgents.StubReplay, home);
    }

    [Fact]
    public async Task A_sign_in_declares_terminal_login_and_address_showing_to_the_agent_and_a_run_declares_neither()
    {
        var account = h.Accounts.Add(TestAgents.Stub, h.Home("a"));
        Assert.True(await h.Fleet.SignInAsync(account, CancellationToken.None));
        var caps = JsonNode.Parse(File.ReadAllText(Path.Combine(h.Home("a"), "initialize.json")))!["clientCapabilities"]!;
        Assert.True(caps["auth"]!["terminal"]!.GetValue<bool>());
        Assert.True(caps["_meta"]!["terminal-auth"]!.GetValue<bool>());
        Assert.NotNull(caps["elicitation"]!["url"]);

        var (_, facts) = await h.Start(h.Request("stub:say hi", account: account));   // a run answers nothing of a login, so it offers no way to ask one
        await facts.ThroughTurn();
        caps = JsonNode.Parse(File.ReadAllText(Path.Combine(h.Home("a"), "initialize.json")))!["clientCapabilities"]!;
        Assert.Null(caps["auth"]);
        Assert.Null(caps["elicitation"]);
    }

    [Fact]
    public async Task A_terminal_login_is_run_for_the_owner_in_the_account_s_home_its_address_is_handed_on_and_the_sign_in_is_asked_again_when_it_ends()
    {
        var account = SignedOutAccount(Initialized(Terminal("claude-ai-login", "--claudeai"), Terminal("console-login", "--console")), "login-hold");
        var asked = new TaskCompletionSource<SignInAsk>();
        var phases = new List<SignInPhase>();
        var signing = h.Fleet.SignInAsync(account, CancellationToken.None, phases.Add, a => asked.TrySetResult(a));

        var ask = await asked.Task.WaitAsync(Harness.Guard);   // the address, read from what the login says, never the escape round it
        Assert.Equal(("https://login.test/authorize?abc", null), (ask.Url, ask.Code));
        Assert.Equal(AccountState.SignedOut, h.Accounts.List().Single().State);   // the owner has not finished
        File.Delete(Path.Combine(h.Home("a"), "login-hold"));

        Assert.True(await signing.WaitAsync(Harness.Guard));
        Assert.Equal("--cli auth login --claudeai", File.ReadAllText(Path.Combine(h.Home("a"), "login-args")));   // the subscription's, never the console's pay-per-use one
        Assert.Equal([SignInPhase.Starting, SignInPhase.Browser, SignInPhase.Checking], phases);
        Assert.Equal(AccountState.Ready, h.Accounts.List().Single().State);
    }

    [Fact]
    public async Task A_login_that_ends_without_signing_in_is_a_failed_sign_in_and_one_that_offers_only_a_pay_per_use_method_runs_nothing()
    {
        var account = SignedOutAccount(Initialized(Terminal("claude-ai-login", "--claudeai")), "login-refused");
        Assert.False(await h.Fleet.SignInAsync(account, CancellationToken.None));
        Assert.Equal(AccountState.SignedOut, h.Accounts.List().Single().State);

        File.Delete(Path.Combine(h.Home("a"), "login-args"));
        File.WriteAllText(Path.Combine(h.Home("a"), "replay.json"), new JsonObject { ["initialize"] = Initialized(Terminal("console-login", "--console")) }.ToJsonString());
        Assert.Equal(SignInWhy.NoMethod, (await Assert.ThrowsAsync<SignInStopped>(() => h.Fleet.SignInAsync(account, CancellationToken.None))).Why);
        Assert.False(File.Exists(Path.Combine(h.Home("a"), "login-args")));
    }

    [Fact]
    public async Task A_device_code_login_asks_the_client_to_show_its_address_and_code_which_is_accepted_and_is_preferred_to_the_login_that_opens_a_browser_unseen()
    {
        var account = SignedOutAccount(Initialized(
            new JsonObject { ["id"] = "api-key", ["name"] = "API Key", ["_meta"] = new JsonObject { ["api-key"] = new JsonObject { ["provider"] = "openai" } } },
            new JsonObject { ["id"] = "chat-gpt", ["name"] = "ChatGPT" },
            new JsonObject { ["id"] = "chat-gpt-device-code", ["name"] = "ChatGPT (device code)" }), "login-elicit", "login-hold");
        var asked = new TaskCompletionSource<SignInAsk>();
        var signing = h.Fleet.SignInAsync(account, CancellationToken.None, null, a => asked.TrySetResult(a));

        var ask = await asked.Task.WaitAsync(Harness.Guard);
        Assert.Equal(("https://login.test/device", "ABCD-1234"), (ask.Url, ask.Code));
        File.Delete(Path.Combine(h.Home("a"), "login-hold"));

        Assert.True(await signing.WaitAsync(Harness.Guard));
        Assert.Equal("chat-gpt-device-code", File.ReadAllText(Path.Combine(h.Home("a"), "authenticated")));
        Assert.Equal("accept", File.ReadAllText(Path.Combine(h.Home("a"), "elicit-answer")));
    }
}
