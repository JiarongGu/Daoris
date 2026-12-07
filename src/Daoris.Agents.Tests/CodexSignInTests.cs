using System.Diagnostics;
using Xunit;

namespace Daoris.Agents.Tests;

/// <summary>The Codex kind signs in through its app-server's own login (docs/rebuild/02-agents.md, the sign-in): the stub's app-server answers it in the schema's shapes (`Login` in the
/// stub), in the account's home as `CODEX_HOME` names it, so what the stub keeps there shows where the login ran.</summary>
[Trait("Category", "Process")]
public class CodexSignInTests : IDisposable
{
    readonly Harness h = new();

    public void Dispose() => h.Dispose();

    static AccountId SignedOut(Harness at, params string[] files)
    {
        var home = at.Home("a");
        Directory.CreateDirectory(home);
        foreach (var file in files.Append("signed-out")) File.WriteAllText(Path.Combine(home, file), "");
        return at.Accounts.Add(AgentId.CodexAcp, home);
    }

    string Kept(string file) => File.ReadAllText(Path.Combine(h.Home("a"), file));

    [Fact]
    public async Task The_browser_login_hands_its_address_to_the_card_and_signs_in_in_the_account_s_own_home_once_the_server_says_it_completed()
    {
        var id = SignedOut(h, "login-hold");
        var phases = new List<SignInPhase>();
        var asked = new TaskCompletionSource<SignInAsk>();
        var signing = h.Fleet.SignInAsync(id, CancellationToken.None, phases.Add, a => asked.TrySetResult(a));

        var ask = await asked.Task.WaitAsync(Harness.Guard);
        Assert.Equal(("https://auth.test/oauth/authorize?state=s", null), (ask.Url, ask.Code));
        Assert.Equal(AccountState.SignedOut, h.Accounts.List().Single().State);   // the owner has not finished
        File.Delete(Path.Combine(h.Home("a"), "login-hold"));

        Assert.True(await signing.WaitAsync(Harness.Guard));
        Assert.Equal([SignInPhase.Starting, SignInPhase.Browser, SignInPhase.Checking], phases);
        Assert.Equal(AccountState.Ready, h.Accounts.List().Single().State);
        Assert.Equal("chatgpt\n", Kept("login-started"));   // the browser login, run where the account's home is CODEX_HOME
    }

    [Fact]
    public async Task Where_the_browser_login_cannot_start_the_device_code_login_hands_its_address_and_code_to_the_card_and_signs_in()
    {
        var id = SignedOut(h, "browser-refused");
        SignInAsk? ask = null;

        Assert.True(await h.Fleet.SignInAsync(id, CancellationToken.None, null, a => ask = a).WaitAsync(Harness.Guard));
        Assert.Equal(("https://auth.test/codex/device", "WXYZ-9876"), (ask!.Url, ask.Code));
        Assert.Equal("chatgpt\nchatgptDeviceCode\n", Kept("login-started"));
    }

    [Fact]
    public async Task A_login_the_server_says_did_not_complete_stops_the_sign_in_with_the_server_s_reason_and_the_account_stays_signed_out()
    {
        var id = SignedOut(h, "login-refused");

        var stopped = await Assert.ThrowsAsync<SignInStopped>(() => h.Fleet.SignInAsync(id, CancellationToken.None).WaitAsync(Harness.Guard));

        Assert.Equal(SignInWhy.LoginFailed, stopped.Why);
        Assert.Contains("access_denied", stopped.Message);   // the fleet's log line carries it; the card says the login failed
        Assert.Equal(AccountState.SignedOut, h.Accounts.List().Single().State);
    }

    [Fact]
    public async Task Where_the_browser_login_cannot_start_and_the_account_has_device_code_sign_in_off_the_card_says_to_turn_it_on_or_sign_in_again_by_the_browser()
    {
        var id = SignedOut(h, "browser-refused", "device-off");

        var verdict = await new AccountRows(h.Accounts, h.Fleet, h.Clock).SignInAsync(id, CancellationToken.None).WaitAsync(Harness.Guard);

        Assert.False(verdict.SignedIn);
        Assert.Equal("agents.account.stopped.device-off", verdict.Words.Key);
    }

    // The owner's cancel (a switch-off or a remove ends the sign-in's token) and the fleet's time limit end the same way: the login is cancelled on the server by its id, and the server ends.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_sign_in_the_owner_cancels_or_nobody_finishes_in_time_cancels_the_login_on_the_server_and_ends_the_server(bool late)
    {
        using var timed = new Harness(with: o => o with { SignInTimeout = late ? TimeSpan.FromSeconds(5) : TimeSpan.FromMinutes(5) });   // long enough for the login to start on a loaded machine
        var id = SignedOut(timed, "login-hold");
        using var cancel = new CancellationTokenSource();
        var asked = new TaskCompletionSource<SignInAsk>();
        var signing = timed.Fleet.SignInAsync(id, cancel.Token, null, a => asked.TrySetResult(a));
        await asked.Task.WaitAsync(Harness.Guard);   // the login is under way

        if (late) Assert.Equal(SignInWhy.Timeout, (await Assert.ThrowsAsync<SignInStopped>(() => signing.WaitAsync(Harness.Guard))).Why);
        else
        {
            cancel.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => signing.WaitAsync(Harness.Guard));
        }

        var home = timed.Home("a");
        Assert.Equal("login-browser", File.ReadAllText(Path.Combine(home, "login-cancelled")));
        Assert.True(Ended(int.Parse(File.ReadAllText(Path.Combine(home, "login-pid")))));
    }

    static bool Ended(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return process.HasExited;
        }
        catch (ArgumentException) { return true; }   // no process has the id now
    }
}
