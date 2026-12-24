using System.Threading.Channels;
using Daoris.Hal.Protocol;
using Daoris.Runtime;
using static Daoris.Accounts.Tests.Desk;

namespace Daoris.Accounts.Tests;

/// <summary>A new sign-in from the press to the account that is ready, and every way it can stop before that (note 201).</summary>
public sealed class SignInTests
{
    const string Page = "https://example.org/start";

    /// <summary>A provider whose sign-in goes on only as the test lets it.</summary>
    sealed class Gate
    {
        readonly Channel<string> steps = Channel.CreateUnbounded<string>();
        public List<string> Log { get; } = [];
        public string? Who { get; set; } = "me@example.org";
        public void Go(string step) => steps.Writer.TryWrite(step);
        public AccountAccess Access(string? siteHome = "~/.work", bool pastes = false) => new("WORK_HOME", async (process, login, show, ct) =>
        {
            void Said(string what) { lock (Log) Log.Add(what); }
            async Task Step(string name)
            {
                if (await steps.Reader.ReadAsync(ct) is var next && next != name) throw new IOException(next);
            }
            Said(login ? process.ByCode ? "code" : "page" : "check");
            try
            {
                if (login)
                {
                    await Step("open");
                    show(new(Page, process.ByCode ? "AB-12" : null) { Pastes = pastes });
                    if (pastes) Said(await process.PastedAsync(ct));
                    await Step("take");
                    process.Authenticated();
                }
                await Step("read");
                return process.Identified(Who is null ? new(AccountPhase.SignedOut) : new(AccountPhase.SignedIn, Who, ["small"]));
            }
            finally { Said("end"); }
        }) { SiteHome = siteHome, ByCode = true };
    }

    static Desk Open(Gate gate, AccountAccess? access = null, params Account[] accounts)
    {
        var desk = new Desk(new(), ("one", access ?? gate.Access()));
        desk.Book.Person = new("C:/people/me", () => "/bin") { Separate = "D:/desk/accounts" };
        desk.Book.Configure((accounts.Length > 0 ? accounts : [Named("me")]).Select(a => ("one", a)));
        return desk;
    }

    [Fact]
    public async Task A_sign_in_says_how_far_it_is_and_until_when_its_page_holds()
    {
        var gate = new Gate();
        await using var desk = Open(gate);
        Assert.True(desk.Book.Press("login", "a", "one", "me", null));
        var starting = await desk.Until("one", a => a.Step == SignInStep.Starting);
        Assert.Null(starting.Prompt);
        gate.Go("open");
        var waiting = await desk.Until("one", a => a.Step == SignInStep.Waiting);
        Assert.True(waiting.Prompt!.Until > desk.Clock.GetUtcNow());
        // Whoever signed in on the page is done with it, so nobody is sent there again while the account is read.
        gate.Go("take");
        var reading = await desk.Until("one", a => a.Step == SignInStep.Reading);
        Assert.Equal((null, "a"), (reading.Prompt, reading.Operation));
        gate.Go("read");
        var done = await desk.Until("one", a => a.Operation is null);
        Assert.Equal((null, null, true), (done.Step, done.Problem, done.Ready(done.Report.Phase)));
    }

    [Fact]
    public async Task A_page_nobody_finished_in_time_says_so_and_can_be_asked_for_again()
    {
        var gate = new Gate();
        await using var desk = Open(gate);
        desk.Book.Press("login", "a", "one", "me", null);
        gate.Go("open");
        var until = (await desk.Until("one", a => a.Prompt is not null)).Prompt!.Until!.Value;
        desk.Clock.Now = until;
        var late = await desk.Until("one", a => a.Operation is null);
        Assert.Equal((AccountProblem.SignInTimeout, null, null), (late.Problem, late.Prompt, late.Step));
        Assert.True(desk.Book.Press("login", "b", "one", "me", null));
        Assert.Null((await desk.Until("one", a => a.Operation == "b")).Problem);
    }

    [Fact]
    public async Task A_sign_in_takes_the_place_of_a_check_and_begins_when_that_has_ended()
    {
        var gate = new Gate();
        await using var desk = Open(gate);
        desk.Book.Press("inspect", "look", null, null, null);
        await desk.Until("one", a => a.Operation is not null);
        Assert.True(desk.Book.Press("login", "a", "one", "me", null));
        gate.Go("open");
        await desk.Until("one", a => a is { Operation: "a", Step: SignInStep.Waiting });
        lock (gate.Log) Assert.Equal("page", gate.Log[^1]);
        lock (gate.Log) Assert.Equal(gate.Log.Count(l => l == "check"), gate.Log.Count(l => l == "end"));
    }

    [Fact]
    public async Task Another_way_to_sign_in_replaces_the_one_it_names_and_never_one_the_provider_took()
    {
        var gate = new Gate();
        await using var desk = Open(gate);
        desk.Book.Press("login", "a", "one", "me", null);
        gate.Go("open");
        await desk.Until("one", a => a.Prompt is not null);
        Assert.False(desk.Book.Press("login", "b", "one", "me", null, "code"));
        Assert.False(desk.Book.Press("login", "b", "one", "me", "earlier", "code"));
        Assert.True(desk.Book.Press("login", "b", "one", "me", "a", "code"));
        Assert.Null((await desk.Until("one", a => a.Operation == "b")).Prompt);
        gate.Go("open");
        Assert.Equal("AB-12", (await desk.Until("one", a => a.Prompt is not null)).Prompt!.Code);
        gate.Go("take");
        await desk.Until("one", a => a.Step == SignInStep.Reading);
        Assert.False(desk.Book.Press("login", "c", "one", "me", "b"));
        gate.Go("read");
        Assert.Equal("me@example.org", (await desk.Until("one", a => a.Operation is null)).Identity());
        lock (gate.Log) Assert.Equal(["page", "end", "code", "end"], gate.Log);
    }

    [Fact]
    public async Task A_replaced_sign_in_that_is_cancelled_leaves_the_account_as_it_was_before_both()
    {
        var gate = new Gate();
        await using var desk = Open(gate);
        gate.Go("read");
        desk.Book.Press("refresh", "look", "one", "me", null);
        await desk.Until("one", a => a.ReadAt is not null);
        desk.Book.Press("login", "a", "one", "me", null);
        desk.Book.Press("login", "b", "one", "me", "a", "code");
        desk.Book.Press("cancel", "stop", "one", "me", "b");
        var back = await desk.Until("one", a => a.Operation is null);
        Assert.Equal((AccountPhase.SignedIn, "me@example.org", true), (back.Report.Phase, back.Identity(), back.Ready(back.Report.Phase)));
    }

    [Fact]
    public async Task A_code_the_page_gives_is_handed_to_the_program_that_waits_for_it()
    {
        var gate = new Gate();
        await using var desk = Open(gate, gate.Access(pastes: true));
        desk.Book.Press("login", "a", "one", "me", null);
        gate.Go("open");
        await desk.Until("one", a => a.Prompt?.Pastes == true);
        // More than one line would answer more than was asked.
        Assert.True(desk.Book.Press("return", "r1", "one", "me", "a", address: "first\nsecond"));
        Assert.Equal((AccountProblem.PasteWrong, false), await Told(p => p.Problem is not null));
        Assert.True(desk.Book.Press("return", "r2", "one", "me", "a", address: "  c1#s1 "));
        Assert.Equal((null, true), await Told(p => p.Given));
        gate.Go("take");
        gate.Go("read");
        Assert.True((await desk.Until("one", a => a.Operation is null)).Ready(AccountPhase.SignedIn));
        lock (gate.Log) Assert.Equal(["page", "c1#s1", "end"], gate.Log);

        async Task<(string?, bool)> Told(Func<SignInPrompt, bool> when)
        {
            var prompt = (await desk.Until("one", a => a.Prompt is { } p && when(p))).Prompt!;
            return (prompt.Problem, prompt.Given);
        }
    }

    [Fact]
    public async Task Someone_else_on_the_same_account_is_told_and_who_was_there_is_remembered_while_signed_out()
    {
        var gate = new Gate();
        await using var desk = Open(gate);
        async Task<AccountReading> Read(string? who)
        {
            gate.Who = who;
            gate.Go("read");
            var key = Guid.NewGuid().ToString();
            desk.Book.Press("refresh", key, "one", "me", null);
            await desk.Until("one", a => a.Operation is null && a.ReadAt == desk.Clock.GetUtcNow());
            desk.Clock.Now += TimeSpan.FromSeconds(1);
            return Assert.Single(desk.Provider("one").Accounts);
        }
        Assert.Null((await Read("day@example.org")).Was);
        Assert.Equal("day@example.org", (await Read(null)).Was);
        Assert.Equal("day@example.org", (await Read("night@example.org")).Was);
        Assert.Null((await Read("night@example.org")).Was);
    }

    [Fact]
    public async Task A_separate_sign_in_has_a_folder_of_its_own_and_the_programs_own_is_told_apart()
    {
        var gate = new Gate();
        await using var desk = Open(gate, null, Named("mine"), Named("spelled", null, ("WORK_HOME", "C:\\people\\me\\.work\\")),
            Named("apart", null, ("WORK_HOME", "D:/desk/accounts/one/7f")), Named("chosen", null, ("WORK_HOME", "D:/other")), Named("hill", StandInHost.Hill));
        Assert.Equal("D:/desk/accounts/one", desk.Provider("one").Homes);
        Assert.Equal([true, true, false, false, true], desk.Provider("one").Accounts.Select(a => a.Local));
    }

    [Theory]
    [InlineData("D:/desk/accounts/one/7f", true)]
    [InlineData("D:/desk/accounts-old/7f", false)]
    public async Task Only_a_folder_daoris_named_itself_is_made(string home, bool made)
    {
        var host = new StandInHost();
        host.Programs["tool"] = _ => Task.FromResult(0);
        await using var desk = new Desk(host, ("one", new("WORK_HOME", async (process, _, _, ct) =>
        {
            await process.RunAsync(["tool"], (_, exit, _) => exit(), ct);
            return new(AccountPhase.SignedOut);
        }) { SiteHome = "~/.work" }));
        desk.Book.Person = new("C:/people/me", () => "/bin") { Separate = "D:/desk/accounts" };
        desk.Book.Configure([("one", Named("me", null, ("WORK_HOME", home)))]);
        desk.Book.Press("refresh", "look", "one", "me", null);
        await desk.Until("one", a => a.ReadAt is not null);
        Assert.Equal(made ? home : null, Assert.Single(host.Started).Home);
    }
}
