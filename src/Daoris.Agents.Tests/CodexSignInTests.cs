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
        var id = SignedOut(h, "login-hold", "login-stray");   // another login's end comes first, and is not this one's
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

    // The owner's sign-in of an account in a home of Daoris's own always logs in, since the server still names an account whose stored sign-in was revoked; an account on the
    // machine's own sign-in is read, and logs in only where the server names none (`account add --machine`).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_sign_in_logs_in_though_the_server_names_an_account_unless_the_account_is_the_machine_s_own(bool machine)
    {
        using var at = new Harness(adapters: dir => AgentAdapter.ShippedIn(Path.Combine(dir, "profile")));
        var home = machine ? Path.Combine(at.Dir.Path, "profile", ".codex") : at.Home("a");

        Assert.True(await at.Fleet.SignInAsync(at.Accounts.Add(AgentId.CodexAcp, home), CancellationToken.None).WaitAsync(Harness.Guard));
        Assert.Equal(!machine, File.Exists(Path.Combine(home, "login-started")));
    }

    [Fact]
    public async Task A_login_the_server_says_completed_is_signed_in_though_the_read_of_who_signed_in_fails()
    {
        Assert.True(await h.Fleet.SignInAsync(SignedOut(h, "account-read-fails"), CancellationToken.None).WaitAsync(Harness.Guard));
    }

    [Fact]
    public async Task A_server_that_ends_mid_login_stops_the_sign_in_as_ended()
    {
        var id = SignedOut(h, "login-die");
        Assert.Equal(SignInWhy.Ended, (await Assert.ThrowsAsync<SignInStopped>(() => h.Fleet.SignInAsync(id, CancellationToken.None).WaitAsync(Harness.Guard))).Why);
    }

    // Every Codex app-server's browser login takes one port of the machine, and a second login cancels the first: one Codex sign-in runs at a time.
    [Fact]
    public async Task While_one_Codex_account_signs_in_another_s_sign_in_is_refused_with_words_and_runs_no_login()
    {
        var first = SignedOut(h, "login-hold");
        var asked = new TaskCompletionSource<SignInAsk>();
        var signing = h.Fleet.SignInAsync(first, CancellationToken.None, null, a => asked.TrySetResult(a));
        await asked.Task.WaitAsync(Harness.Guard);

        var second = await new AccountRows(h.Accounts, h.Fleet, h.Clock).SignInAsync(h.Accounts.Add(AgentId.CodexAcp, h.Home("b")), CancellationToken.None).WaitAsync(Harness.Guard);

        Assert.Equal("agents.account.stopped.busy", second.Words.Key);
        Assert.False(File.Exists(Path.Combine(h.Home("b"), "login-started")));
        File.Delete(Path.Combine(h.Home("a"), "login-hold"));
        Assert.True(await signing.WaitAsync(Harness.Guard));
    }

    // What the card does with a step can fail; the agent the sign-in started ends all the same.
    [Theory]
    [InlineData("codex-acp")]
    [InlineData("stub")]
    public async Task A_sign_in_whose_first_step_fails_on_the_card_still_ends_the_agent_it_started(string kind)
    {
        var id = h.Accounts.Add(new AgentId(kind), h.Home("a"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => h.Fleet.SignInAsync(id, CancellationToken.None, p => throw new InvalidOperationException("the card broke")));
        Assert.Empty(new Daoris.Kernel.HeldProcesses(h.Dir.Sub("records")).LivePrograms());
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
    public async Task Where_the_browser_login_cannot_start_and_the_server_has_no_device_code_login_the_card_says_so_and_offers_the_browser_again()
    {
        var id = SignedOut(h, "browser-refused", "device-off");

        var verdict = await new AccountRows(h.Accounts, h.Fleet, h.Clock).SignInAsync(id, CancellationToken.None).WaitAsync(Harness.Guard);

        Assert.False(verdict.SignedIn);
        Assert.Equal(AccountWords.StoppedDeviceOff, verdict.Words.Key);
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
